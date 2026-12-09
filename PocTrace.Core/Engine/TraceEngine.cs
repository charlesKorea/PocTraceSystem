using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Engine.Logic;
using PocTrace.Core.Engine.Validation;
using PocTrace.Core.Enums;
using PocTrace.Core.Infrastructure.Data;
using PocTrace.Core.Models;
using Serilog;

namespace PocTrace.Core.Engine
{
  public class TraceEngine : ITraceEngine
  {
    private readonly IGraphCache _cache;
    private readonly TraceAlgorithm _algorithm;
    private readonly ILogger _logger;
    private readonly TraceValidator _validator;

    public TraceEngine(IGraphCache cache, TraceAlgorithm algorithm, ILogger logger)
    {
      _cache = cache;
      _algorithm = algorithm;
      _logger = logger;
      _validator = new TraceValidator(logger);
    }

    public Task<List<TraceResult>> RunTraceAsync(string targetTag, int limitCount, bool detailedLog = false,
      bool includePartialTagMatch = false)
    {
      return RunTraceAsync(targetTag, limitCount, detailedLog, CancellationToken.None, includePartialTagMatch);
    }

    public Task<List<TraceResult>> RunTraceAsync(
      string targetTag,
      int limitCount,
      bool detailedLog,
      CancellationToken cancellationToken,
      bool includePartialTagMatch = false)
    {
      return Task.Run(
        () => RunTrace(targetTag, limitCount, detailedLog, cancellationToken, includePartialTagMatch),
        cancellationToken);
    }

    public List<TraceResult> RunTrace(
      string targetTag,
      int limitCount,
      bool detailedLog,
      CancellationToken cancellationToken,
      bool includePartialTagMatch = false)
    {
      return RunTrace(targetTag, limitCount, detailedLog, cancellationToken, includePartialTagMatch, false);
    }

    public List<TraceResult> RunTrace(
      string key,
      int limitCount,
      bool detailedLog,
      CancellationToken cancellationToken,
      bool includePartialTagMatch,
      bool byConstructionCode)
    {
      string targetTag = key;
      _logger.Information(
        "🚀 [TraceEngine] Searching for Equipment Line:{Line} Key: {Key} ByConstruction:{ByCode}",
        _cache.DbName, key, byConstructionCode);

      var startPocs = byConstructionCode
        ? _cache.FindStartPocsByConstructionCode(key, includePartialTagMatch)
        : _cache.FindStartPocs(key, includePartialTagMatch);
      if (startPocs == null || !startPocs.Any())
      {
        _logger.Warning("⚠️ No POCs found for {Kind}: {Key}",
          byConstructionCode ? "construction" : "tag", key);
        return new List<TraceResult>();
      }

      // 콤비 부속 POC는 부모 설비로 묶어 Trace (OwnerId는 부속이어도 root로 귀속)
      var equipGroups = startPocs.GroupBy(p => _cache.ResolveCompositeRoot(p.OwnerId));
      var currentDbMap = ResolveUtilityMap();
      var allResults = new List<TraceResult>();

        foreach (var group in equipGroups)
        {
          cancellationToken.ThrowIfCancellationRequested();

          var equipId = group.Key;
          var ownerNode = _cache.GetNode(equipId);
          if (!IsRealEquipment(ownerNode))
            continue;

          var equipName = _cache.GetNodeName(equipId);
          // 검색어("a")가 아닌 DB 정규 Tag("a,b")를 StartEquipmentTag로 사용 — Scrubber 검수 오탐 방지
          var canonicalEquipTag = !string.IsNullOrWhiteSpace(ownerNode?.Tag) ? ownerNode.Tag : targetTag;
          var targets = limitCount > 0 ? group.Take(limitCount) : group;

          foreach (var poc in targets)
          {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
              _algorithm.EnableDetailedDebug = detailedLog;
              var pathResults = _algorithm.TracePath(poc, canonicalEquipTag);

              foreach (var res in pathResults)
              {
                res.StartNodeName = equipName;
                res.StartNodeGUID = equipId;
                res.Line = _cache.DbName;

                var startNode = _cache.GetNode(equipId);
                NodeInfo endNode = null;
                PocData endPoc = null;

                if (res.EndPocId.HasValue)
                {
                  if (res.EndType == EndPointType.Takeoff)
                  {
                    res.TargetNodeGUID = res.EndPocId.Value;
                  }
                  else
                  {
                    endPoc = _cache.GetPoc(res.EndPocId.Value);
                    if (endPoc != null)
                      endNode = _cache.GetNode(endPoc.OwnerId);
                  }
                }
                else
                {
                  var lastStep = res.Steps.LastOrDefault();
                  if (lastStep != null)
                    endNode = _cache.GetNode(lastStep.NodeId);
                }

                if (endNode != null)
                  res.TargetNodeGUID = endNode.InstanceId;

                _validator.Validate(_cache, res, poc, startNode, endNode, endPoc, pathResults, currentDbMap);
              }

              lock (allResults)
              {
                allResults.AddRange(pathResults);
              }
            }
            catch (Exception ex)
            {
              _logger.Error(ex, "🔥 Error tracing POC {Id}", poc.InstanceId);
            }
          }
        }

        return allResults;
    }

    public List<TraceResult> RunBatchTag(string targetTag, bool detailedLog, CancellationToken cancellationToken)
    {
      return RunBatchTag(targetTag, detailedLog, cancellationToken, false);
    }

    public List<TraceResult> RunBatchTag(
      string key,
      bool detailedLog,
      CancellationToken cancellationToken,
      bool byConstructionCode)
    {
      string tag = (key ?? "").Trim();
      var placed = PlacedNodes(tag, byConstructionCode);
      if (placed.Count == 0)
      {
        return new List<TraceResult>
        {
          new TraceResult
          {
            StartEquipmentTag = tag,
            Line = _cache.DbName,
            ResultLabel = BatchPlacement.Unplaced,
            EndType = EndPointType.Empty,
            TracedAt = DateTime.Now
          }
        };
      }

      var results = RunTrace(tag, 0, detailedLog, cancellationToken, true, byConstructionCode)
        ?? new List<TraceResult>();
      bool noPipe = results.Count == 0 || results.TrueForAll(r => r != null && r.EndType == EndPointType.Empty);
      if (!noPipe)
        return results;

      if (results.Count == 0)
      {
        foreach (var node in placed)
        {
          results.Add(new TraceResult
          {
            StartEquipmentTag = !string.IsNullOrWhiteSpace(node.Tag) ? node.Tag : tag,
            StartNodeName = node.Name,
            StartNodeGUID = node.InstanceId,
            Line = _cache.DbName,
            EndType = EndPointType.Empty,
            ResultLabel = BatchPlacement.Undesigned,
            TracedAt = DateTime.Now
          });
        }
        return results;
      }

      foreach (var row in results)
      {
        if (row != null && string.IsNullOrEmpty(row.ResultLabel))
          row.ResultLabel = BatchPlacement.Undesigned;
      }
      return results;
    }

    private List<NodeInfo> PlacedNodes(string key, bool byConstructionCode)
    {
      var placed = new List<NodeInfo>();
      var nodes = byConstructionCode
        ? _cache.FindNodesByConstructionCode(key, true)
        : _cache.FindNodesByTag(key, true);
      if (nodes == null)
        return placed;
      foreach (var node in nodes)
      {
        if (IsRealEquipment(node))
          placed.Add(node);
      }
      return placed;
    }

    private Dictionary<string, Dictionary<string, string>> ResolveUtilityMap()
    {
      return PocTrace.Core.Infrastructure.UtMapAlias.Resolve(_cache.UtilityMaps, _cache.DbName);
    }

    private bool IsRealEquipment(NodeInfo node)
    {
      if (node == null)
        return false;
      if (DdwLine.IsCacheKey(_cache.DbName))
        return node.Type == NodeType.Equipment || IsFacility(node.Sub1Name);
      if (string.IsNullOrEmpty(node.Sub1Name))
        return false;

      return node.Sub1Name.StartsWith("1-") ||
             node.Sub1Name.StartsWith("2-") ||
             node.Sub1Name.StartsWith("4-") ||
             node.Sub1Name.StartsWith("6-");
    }

    private static bool IsFacility(string sub1)
    {
      return !string.IsNullOrEmpty(sub1)
        && sub1.StartsWith("7-", StringComparison.OrdinalIgnoreCase);
    }
  }
}

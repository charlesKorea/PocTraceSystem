using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Engine.Logic;
using PocTrace.Core.Engine.Validation;
using PocTrace.Core.Enums;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Infrastructure.Data;
using PocTrace.Core.Models;
using Serilog;
using System.Text;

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

        // 같은 설비의 POC를 모두 추적한 뒤, poc no를 포함한 훅업넘버 중복을 본다.
        _validator.ApplyDdwHookupDuplicates(_cache, allResults);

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
        LogPlacementMiss(tag, byConstructionCode);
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
      if ((nodes == null || nodes.Count == 0)
          && !byConstructionCode
          && DdwLine.IsCacheKey(_cache.DbName))
      {
        // DDW: Tag 인덱스에 없고 건설코드만 있는 경우(캐시 Tag 공백·업로드가 건설코드인 경우)
        nodes = _cache.FindNodesByConstructionCode(key, true);
        if (nodes != null && nodes.Count > 0)
        {
          JHookLog.Write(
            "Placement",
            "key='" + key + "' tagMiss constructionHit=" + nodes.Count
            + " db=" + (_cache.DbName ?? ""));
        }
      }
      if (nodes == null)
        return placed;
      foreach (var node in nodes)
      {
        if (IsRealEquipment(node))
          placed.Add(node);
      }
      if (nodes.Count > 0 && placed.Count == 0)
      {
        var sb = new StringBuilder();
        sb.Append("key='").Append(key).Append("' rawHits=").Append(nodes.Count)
          .Append(" realEquipment=0 (IsRealEquipment 필터) db=").Append(_cache.DbName ?? "");
        int n = Math.Min(nodes.Count, 12);
        for (int i = 0; i < n; i++)
        {
          var node = nodes[i];
          if (node == null) continue;
          sb.AppendLine();
          sb.Append("  raw[").Append(i).Append("] type=").Append(node.Type)
            .Append(" sub1=").Append(node.Sub1Name ?? "")
            .Append(" tag=").Append(node.Tag ?? "")
            .Append(" code=").Append(node.ConstructionCode ?? "")
            .Append(" name=").Append(node.Name ?? "")
            .Append(" id=").Append(node.InstanceId);
        }
        JHookLog.WriteBlock("Placement.FilteredOut", sb.ToString());
        _logger.Warning("{Msg}", sb.ToString());
      }
      return placed;
    }

    private void LogPlacementMiss(string key, bool byConstructionCode)
    {
      try
      {
        var sb = new StringBuilder();
        sb.AppendLine("UNPLACED key='" + key + "' byConstructionCode=" + byConstructionCode
          + " db=" + (_cache.DbName ?? "")
          + " cacheInit=" + (_cache != null && _cache.IsInitialized));
        int nodeCount = 0;
        int tagExact = 0;
        int codeExact = 0;
        int tagEq = 0;
        int codeEq = 0;
        if (_cache != null && _cache.IsInitialized)
        {
          foreach (var n in _cache.EnumerateNodes())
          {
            if (n == null) continue;
            nodeCount++;
          }
          var byTag = _cache.FindNodesByTag(key, true) ?? Array.Empty<NodeInfo>();
          var byCode = _cache.FindNodesByConstructionCode(key, true) ?? Array.Empty<NodeInfo>();
          tagExact = byTag.Count;
          codeExact = byCode.Count;
          foreach (var n in byTag)
            if (IsRealEquipment(n)) tagEq++;
          foreach (var n in byCode)
            if (IsRealEquipment(n)) codeEq++;
          sb.AppendLine("cache.nodes=" + nodeCount
            + " FindNodesByTag.raw=" + tagExact + " .realEq=" + tagEq
            + " FindNodesByConstructionCode.raw=" + codeExact + " .realEq=" + codeEq);
          AppendHitSamples(sb, "tag", byTag);
          AppendHitSamples(sb, "code", byCode);
          if (tagExact == 0 && codeExact == 0)
          {
            sb.AppendLine("hint: 캐시 인덱스에 Tag/건설코드 키가 없음.");
            sb.AppendLine("hint: Admin 캐시 생성 시 BimYn=1 제외·Classify=Unknown 제외·Architecture 제외 가능.");
            sb.AppendLine("hint: DdwTraceBench(live DB)는 캐시 필터 없이 배치로 보일 수 있음.");
            // Name 부분 일치 샘플(최대 8)
            int nameHits = 0;
            foreach (var n in _cache.EnumerateNodes())
            {
              if (n == null || string.IsNullOrEmpty(n.Name)) continue;
              if (n.Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0
                  && (n.Tag == null || n.Tag.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0)
                  && (n.ConstructionCode == null
                      || n.ConstructionCode.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0))
                continue;
              sb.Append("  nameScan type=").Append(n.Type)
                .Append(" tag=").Append(n.Tag ?? "")
                .Append(" code=").Append(n.ConstructionCode ?? "")
                .Append(" name=").Append(n.Name ?? "")
                .Append(" sub1=").Append(n.Sub1Name ?? "")
                .AppendLine();
              nameHits++;
              if (nameHits >= 8) break;
            }
            sb.AppendLine("nameScan.hits=" + nameHits + " (캐시에 유사 문자열 존재 여부)");
          }
        }
        else
        {
          sb.AppendLine("hint: GraphCache 미초기화 — Web/UI에서 Cache 불러오기 후 Trace.");
        }
        string text = sb.ToString();
        JHookLog.WriteBlock("Placement.Unplaced", text);
        _logger.Warning("{Msg}", text);
      }
      catch (Exception ex)
      {
        _logger.Warning(ex, "LogPlacementMiss failed for {Key}", key);
      }
    }

    private static void AppendHitSamples(StringBuilder sb, string label, IReadOnlyList<NodeInfo> nodes)
    {
      if (nodes == null || nodes.Count == 0)
        return;
      int n = Math.Min(nodes.Count, 8);
      for (int i = 0; i < n; i++)
      {
        var node = nodes[i];
        if (node == null) continue;
        sb.Append("  ").Append(label).Append("[").Append(i).Append("] type=").Append(node.Type)
          .Append(" sub1=").Append(node.Sub1Name ?? "")
          .Append(" tag=").Append(node.Tag ?? "")
          .Append(" code=").Append(node.ConstructionCode ?? "")
          .Append(" name=").Append(node.Name ?? "")
          .Append(" id=").Append(node.InstanceId)
          .AppendLine();
      }
    }

    private Dictionary<string, Dictionary<string, string>> ResolveUtilityMap()
    {
      return PocTrace.Core.Infrastructure.UtMapAlias.Resolve(_cache.UtilityMaps, _cache.DbName);
    }

    private bool IsRealEquipment(NodeInfo node)
    {
      if (node == null)
        return false;
      // 일배치 Tag 목록은 Sub1 1-·6-만이다. Tag를 직접 넣으면 DDW는 캐시가 설비로 분류한 노드를 본다.
      // Sub1 environment 처럼 1-부터 7- 접두사가 아닌 설비도 시작점이 된다.
      if (DdwLine.IsCacheKey(_cache.DbName))
        return IsDdwStartEquipment(node);
      return EquipmentSub1Scope.IsPocLookup(node.Sub1Name);
    }

    private static bool IsDdwStartEquipment(NodeInfo node)
    {
      if (IsGratingOrBim(node.Sub1Name))
        return false;
      if (node.Type == NodeType.Equipment)
        return true;
      if (EquipmentSub1Scope.IsPocLookup(node.Sub1Name))
        return true;
      if (!DdwTypeCodes.IsEquipmentModelTypeCode(node.ModelType))
        return false;
      // 구캐시: Classify가 Fitting을 먼저 태워 type=Fitting으로 남은 설비(model_type 50594049, sub1=environment 등)
      if (node.Type != NodeType.Equipment)
      {
        JHookLog.Write(
          "Placement",
          "treat ModelType equipment as realEq despite Type=" + node.Type
          + " modelType=" + node.ModelType
          + " sub1=" + (node.Sub1Name ?? "")
          + " tag=" + (node.Tag ?? "")
          + " code=" + (node.ConstructionCode ?? ""));
      }
      return true;
    }

    private static bool IsGratingOrBim(string sub1)
    {
      string sub = sub1 ?? "";
      return sub.IndexOf("GRATING", StringComparison.OrdinalIgnoreCase) >= 0
        || string.Equals(sub, "BIM", StringComparison.OrdinalIgnoreCase);
    }
  }
}

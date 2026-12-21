using System;
using System.Collections.Generic;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.Reporting
{
  /// <summary>
  /// 최초 배치 연도별로 현재 POC 수량과 상위 오류 점유율을 만든다.
  /// 점유율 = 그 해 POC에서 난 해당 오류 건수 / 그 해 POC 수량.
  /// </summary>
  public static class PlacementYearStatsBuilder
  {
    public const string UnknownYear = "날짜없음";

    public static List<PlacementYearStatDto> Build(
      IList<TraceResult> results,
      IDictionary<Guid, DateTime> firstPlaced,
      string error1,
      string error2,
      Func<string, string> normalizeIssue)
    {
      var byYear = new Dictionary<string, YearAccum>(StringComparer.Ordinal);
      var order = new List<string>();
      if (results == null)
        return new List<PlacementYearStatDto>();

      for (int i = 0; i < results.Count; i++)
      {
        var row = results[i];
        if (row == null) continue;
        string year = YearOf(row.StartNodeGUID, firstPlaced);
        YearAccum accum;
        if (!byYear.TryGetValue(year, out accum))
        {
          accum = new YearAccum();
          byYear[year] = accum;
          order.Add(year);
        }
        accum.PocCount++;
        if (row.StartNodeGUID != Guid.Empty)
          accum.Tags.Add(row.StartNodeGUID);
        if (!string.IsNullOrWhiteSpace(row.StartEquipmentTag))
          accum.TagNames.Add(row.StartEquipmentTag.Trim());

        if (row.IssueList == null) continue;
        for (int issueIndex = 0; issueIndex < row.IssueList.Count; issueIndex++)
        {
          string title = normalizeIssue != null
            ? normalizeIssue(row.IssueList[issueIndex])
            : (row.IssueList[issueIndex] ?? string.Empty).Trim();
          if (string.IsNullOrEmpty(title)) continue;
          if (!string.IsNullOrEmpty(error1) && string.Equals(title, error1, StringComparison.Ordinal))
            accum.Error1Count++;
          if (!string.IsNullOrEmpty(error2) && string.Equals(title, error2, StringComparison.Ordinal))
            accum.Error2Count++;
        }
      }

      order.Sort(CompareYear);
      var list = new List<PlacementYearStatDto>();
      for (int i = 0; i < order.Count; i++)
      {
        string year = order[i];
        YearAccum accum = byYear[year];
        int tagCount = accum.TagNames.Count > 0 ? accum.TagNames.Count : accum.Tags.Count;
        list.Add(new PlacementYearStatDto
        {
          Year = year,
          TagCount = tagCount,
          PocCount = accum.PocCount,
          Error1Count = accum.Error1Count,
          Error2Count = accum.Error2Count,
          Error1SharePct = Share(accum.Error1Count, accum.PocCount),
          Error2SharePct = Share(accum.Error2Count, accum.PocCount)
        });
      }
      return list;
    }

    public static List<string> TopTwoErrors(Dictionary<string, int> errorStats)
    {
      var ranked = new List<KeyValuePair<string, int>>();
      if (errorStats != null)
      {
        foreach (var pair in errorStats)
        {
          string name = (pair.Key ?? string.Empty).Trim();
          if (name.Length == 0 || name == "+" || pair.Value <= 0) continue;
          ranked.Add(new KeyValuePair<string, int>(name, pair.Value));
        }
      }
      ranked.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
      {
        int cmp = b.Value.CompareTo(a.Value);
        return cmp != 0 ? cmp : string.Compare(a.Key, b.Key, StringComparison.Ordinal);
      });
      var top = new List<string>();
      for (int i = 0; i < ranked.Count && top.Count < 2; i++)
        top.Add(ranked[i].Key);
      return top;
    }

    private static string YearOf(Guid instanceId, IDictionary<Guid, DateTime> firstPlaced)
    {
      DateTime placed;
      if (firstPlaced != null && instanceId != Guid.Empty && firstPlaced.TryGetValue(instanceId, out placed))
        return placed.Year.ToString();
      return UnknownYear;
    }

    private static double Share(int errorCount, int pocCount)
    {
      if (pocCount <= 0) return 0;
      return Math.Round(errorCount * 1000.0 / pocCount) / 10.0;
    }

    private static int CompareYear(string a, string b)
    {
      bool aUnknown = string.Equals(a, UnknownYear, StringComparison.Ordinal);
      bool bUnknown = string.Equals(b, UnknownYear, StringComparison.Ordinal);
      if (aUnknown && bUnknown) return 0;
      if (aUnknown) return 1;
      if (bUnknown) return -1;
      return string.Compare(a, b, StringComparison.Ordinal);
    }

    private sealed class YearAccum
    {
      public int PocCount;
      public int Error1Count;
      public int Error2Count;
      public readonly HashSet<Guid> Tags = new HashSet<Guid>();
      public readonly HashSet<string> TagNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }
  }
}

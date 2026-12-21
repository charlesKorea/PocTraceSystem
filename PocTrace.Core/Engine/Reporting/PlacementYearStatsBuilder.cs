using System;
using System.Collections.Generic;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.Reporting
{
  /// <summary>
  /// 설비 배관 마지막 수정 연도별로 상위 오류 점유율을 만든다.
  /// 점유율 = 그 해 오류 건수 / 현재 그 오류 전체 건수.
  /// 2020년 이전과 상위 오류가 0건인 연도는 넣지 않는다.
  /// </summary>
  public static class PlacementYearStatsBuilder
  {
    public const int FirstYear = 2020;

    public static List<PlacementYearStatDto> Build(
      IList<TraceResult> results,
      string error1,
      string error2,
      Func<string, string> normalizeIssue)
    {
      var list = new List<PlacementYearStatDto>();
      if (results == null)
        return list;

      var lastPipeByTag = LastPipeModifiedByTag(results);
      var byYear = new Dictionary<int, YearAccum>();
      int total1 = 0;
      int total2 = 0;

      for (int i = 0; i < results.Count; i++)
      {
        var row = results[i];
        if (row == null) continue;
        CountErrors(row, error1, error2, normalizeIssue, ref total1, ref total2);

        string tag = (row.StartEquipmentTag ?? string.Empty).Trim();
        DateTime modified;
        if (tag.Length == 0 || !lastPipeByTag.TryGetValue(tag, out modified))
          continue;
        int year = modified.Year;
        if (year < FirstYear)
          continue;

        YearAccum accum;
        if (!byYear.TryGetValue(year, out accum))
        {
          accum = new YearAccum();
          byYear[year] = accum;
        }
        CountErrors(row, error1, error2, normalizeIssue, ref accum.Error1Count, ref accum.Error2Count);
      }

      var years = new List<int>(byYear.Keys);
      years.Sort();
      for (int i = 0; i < years.Count; i++)
      {
        int year = years[i];
        YearAccum accum = byYear[year];
        if (accum.Error1Count <= 0 && accum.Error2Count <= 0)
          continue;
        list.Add(new PlacementYearStatDto
        {
          Year = year.ToString(),
          Error1Count = accum.Error1Count,
          Error2Count = accum.Error2Count,
          Error1SharePct = Share(accum.Error1Count, total1),
          Error2SharePct = Share(accum.Error2Count, total2)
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

    private static Dictionary<string, DateTime> LastPipeModifiedByTag(IList<TraceResult> results)
    {
      var map = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
      for (int i = 0; i < results.Count; i++)
      {
        var row = results[i];
        if (row == null || row.Steps == null) continue;
        string tag = (row.StartEquipmentTag ?? string.Empty).Trim();
        if (tag.Length == 0) continue;
        for (int s = 0; s < row.Steps.Count; s++)
        {
          var step = row.Steps[s];
          if (step == null || !step.OpTime.HasValue) continue;
          string nodeType = step.NodeType ?? string.Empty;
          if (nodeType.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) < 0)
            continue;
          DateTime prev;
          if (!map.TryGetValue(tag, out prev) || step.OpTime.Value > prev)
            map[tag] = step.OpTime.Value;
        }
      }
      return map;
    }

    private static void CountErrors(
      TraceResult row,
      string error1,
      string error2,
      Func<string, string> normalizeIssue,
      ref int count1,
      ref int count2)
    {
      if (row.IssueList == null) return;
      for (int issueIndex = 0; issueIndex < row.IssueList.Count; issueIndex++)
      {
        string title = normalizeIssue != null
          ? normalizeIssue(row.IssueList[issueIndex])
          : (row.IssueList[issueIndex] ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(title)) continue;
        if (!string.IsNullOrEmpty(error1) && string.Equals(title, error1, StringComparison.Ordinal))
          count1++;
        if (!string.IsNullOrEmpty(error2) && string.Equals(title, error2, StringComparison.Ordinal))
          count2++;
      }
    }

    private static double Share(int errorCount, int totalCount)
    {
      if (totalCount <= 0) return 0;
      return Math.Round(errorCount * 1000.0 / totalCount) / 10.0;
    }

    private sealed class YearAccum
    {
      public int Error1Count;
      public int Error2Count;
    }
  }
}

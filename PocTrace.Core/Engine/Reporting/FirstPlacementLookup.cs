using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using Dapper;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Infrastructure.Data;
using Serilog;

namespace PocTrace.Core.Engine.Reporting
{
  /// <summary>
  /// 설비 InstanceId의 최초 배치 시각. GraphCache에는 넣지 않고 Daily Report 집계 때만 DB를 읽는다.
  /// DDW는 live∪HIST 최소 version_sequence → TB_VERSIONS.LAST_UPDATE.
  /// S5D는 ObjectInstanceLog의 InstanceID별 최소 OPTIME.
  /// </summary>
  public static class FirstPlacementLookup
  {
    public static Dictionary<Guid, DateTime> Load(string connectionString, string dbName, ILogger log)
    {
      var map = new Dictionary<Guid, DateTime>();
      if (string.IsNullOrWhiteSpace(connectionString) || string.IsNullOrWhiteSpace(dbName))
        return map;

      try
      {
        using (var conn = new SqlConnection(connectionString))
        {
          conn.Open();
          IEnumerable<PlacementRow> rows = DdwLine.IsCacheKey(dbName)
            ? QueryDdw(conn, log)
            : QueryS5d(conn, dbName);
          foreach (var row in rows)
          {
            if (row == null || row.InstanceId == Guid.Empty || !row.FirstPlacedAt.HasValue)
              continue;
            DateTime placed = row.FirstPlacedAt.Value;
            DateTime prev;
            if (!map.TryGetValue(row.InstanceId, out prev) || placed < prev)
              map[row.InstanceId] = placed;
          }
        }
      }
      catch (Exception ex)
      {
        if (log != null)
          log.Warning(ex, "[FirstPlacement][{Db}] lookup failed", dbName);
      }
      return map;
    }

    private static IEnumerable<PlacementRow> QueryDdw(SqlConnection conn, ILogger log)
    {
      string catalog = DdwLine.CatalogPrefix();
      string models = catalog + ".dbo.TB_MODELINSTANCES";
      string hist = catalog + ".dbo.TB_MODELINSTANCES_HIST";
      string versions = catalog + ".dbo.TB_VERSIONS";
      string histStamp = StampSql(models, hist);
      string liveStamp = StampSql(models, null);
      try
      {
        return conn.Query<PlacementRow>(JoinVersions(histStamp, versions), commandTimeout: 0);
      }
      catch (Exception ex)
      {
        if (log != null)
          log.Warning(ex, "[FirstPlacement] HIST 조회 실패. live version_sequence만 사용");
        return conn.Query<PlacementRow>(JoinVersions(liveStamp, versions), commandTimeout: 0);
      }
    }

    private static string StampSql(string models, string hist)
    {
      if (string.IsNullOrEmpty(hist))
      {
        return @"
SELECT CONVERT(uniqueidentifier, mi.INSTANCE_ID) AS InstanceId,
       MIN(CONVERT(bigint, mi.VERSION_SEQUENCE)) AS FirstSeq
FROM " + models + @" mi WITH (NOLOCK)
WHERE mi.VERSION_SEQUENCE < 1000000000
GROUP BY mi.INSTANCE_ID";
      }
      return @"
SELECT CONVERT(uniqueidentifier, u.INSTANCE_ID) AS InstanceId,
       MIN(CONVERT(bigint, u.VERSION_SEQUENCE)) AS FirstSeq
FROM (
  SELECT INSTANCE_ID, VERSION_SEQUENCE
  FROM " + models + @" WITH (NOLOCK)
  WHERE VERSION_SEQUENCE < 1000000000
  UNION ALL
  SELECT INSTANCE_ID, VERSION_SEQUENCE
  FROM " + hist + @" WITH (NOLOCK)
  WHERE VERSION_SEQUENCE < 1000000000
) u
GROUP BY u.INSTANCE_ID";
    }

    private static string JoinVersions(string stampSql, string versions)
    {
      return @"
SELECT s.InstanceId,
       v.LAST_UPDATE AS FirstPlacedAt
FROM (" + stampSql + @") s
LEFT JOIN " + versions + @" v WITH (NOLOCK)
  ON CONVERT(bigint, v.VERSION_NUMBER) = s.FirstSeq";
    }

    private static IEnumerable<PlacementRow> QueryS5d(SqlConnection conn, string dbName)
    {
      string db = SqlIdentifier.QuoteDatabase(dbName);
      string sql = @"
SELECT A.InstanceID AS InstanceId,
       MIN(A.OPTIME) AS FirstPlacedAt
FROM " + db + @".dbo.ObjectInstanceLog A WITH (NOLOCK)
GROUP BY A.InstanceID";
      return conn.Query<PlacementRow>(sql, commandTimeout: 0);
    }

    private sealed class PlacementRow
    {
      public Guid InstanceId { get; set; }
      public DateTime? FirstPlacedAt { get; set; }
    }
  }
}

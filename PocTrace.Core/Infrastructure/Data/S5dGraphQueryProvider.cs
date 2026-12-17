using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Models;
using Serilog;

namespace PocTrace.Core.Infrastructure.Data
{
    /// <summary>S5D SqlQueries 텍스트를 그대로 실행한다. DDW로 재시도하지 않는다.</summary>
    public sealed class S5dGraphQueryProvider : IGraphQueryProvider
    {
        /// <summary>0은 무제한. Dapper 기본 30초는 S5D 전량 조회에서 실행 제한 시간 초과가 된다.</summary>
        private const int CommandTimeoutSeconds = 0;

        public SchemaKind Kind { get { return SchemaKind.S5d; } }

        public async Task<GraphLoadBundle> LoadAsync(IDbConnection connection, string dbName, IProgress<string> progress)
        {
            if (connection == null)
                throw new ArgumentNullException(nameof(connection));
            if (connection.State != ConnectionState.Open)
                connection.Open();

            progress?.Report("   - Fetching Nodes...");
            var nodes = await QueryStep<NodeInfo>(connection, dbName, "nodes", SqlQueries.GetSelectNodes(dbName)).ConfigureAwait(false);

            progress?.Report("   - Fetching POCs...");
            var pocs = await QueryStep<PocData>(connection, dbName, "pocs", SqlQueries.GetSelectPocs(dbName)).ConfigureAwait(false);

            progress?.Report("   - Fetching Nozzle BDI...");
            var bdiRows = await QueryStep<NozzleBdiRow>(connection, dbName, "nozzle BDI", SqlQueries.GetSelectNozzleBdi()).ConfigureAwait(false);
            BdiAttachCounts bdi = ApplyNozzleBdi(pocs, bdiRows);
            Log.Information(
                "[S5D] {Db} 단계 nozzle BDI 매핑 groupedRows={GroupedRows} keys={Keys} pocsFilled={Filled}",
                dbName ?? "",
                bdiRows.Count,
                bdi.Keys,
                bdi.Filled);

            progress?.Report("   - Fetching Pipes...");
            var pipes = await QueryStep<PipeData>(connection, dbName, "pipes", SqlQueries.GetSelectPipes(dbName)).ConfigureAwait(false);
            for (int i = 0; i < pipes.Count; i++)
                pipes[i].EnsureThreeS5dSlots();

            progress?.Report("   - Fetching Takeoffs...");
            var takeoffs = await QueryStep<TakeoffData>(connection, dbName, "takeoffs", SqlQueries.GetSelectTakeoffs(dbName)).ConfigureAwait(false);

            progress?.Report("   - Fetching HookupNumbers...");
            var dyn = await QueryStep<DynamicPropertiesData>(connection, dbName, "hookup", SqlQueries.GetDynamicPropertiesQuery(dbName)).ConfigureAwait(false);
            LogHookupAudit(dbName, nodes, pocs, pipes, dyn);

            return new GraphLoadBundle
            {
                Nodes = nodes,
                Pocs = pocs,
                Pipes = pipes,
                Takeoffs = takeoffs,
                HookupNumbers = dyn
            };
        }

        /// <summary>
        /// 값 전문은 남기지 않고 OWNERID가 어느 S5D id 종류와 맞는지만 집계한다.
        /// hookupOwners=0이면 원본 view 결과가 실제 공백이고, pocPointOwner가 있으면 Pipe 시트가 PointID로 읽어야 한다.
        /// </summary>
        private static void LogHookupAudit(
            string dbName,
            IList<NodeInfo> nodes,
            IList<PocData> pocs,
            IList<PipeData> pipes,
            IList<DynamicPropertiesData> dyn)
        {
            var hookupOwners = new HashSet<Guid>(
                (dyn ?? new List<DynamicPropertiesData>())
                    .Where(x => x != null && x.PointID != Guid.Empty && !string.IsNullOrWhiteSpace(x.HookupNumber))
                    .Select(x => x.PointID));
            var pipeIds = new HashSet<Guid>((pipes ?? new List<PipeData>()).Where(x => x != null).Select(x => x.PipeId));
            var pocPointIds = new HashSet<Guid>((pocs ?? new List<PocData>()).Where(x => x != null).Select(x => x.PointID));
            var pocInstanceIds = new HashSet<Guid>((pocs ?? new List<PocData>()).Where(x => x != null).Select(x => x.InstanceId));
            var nodeIds = new HashSet<Guid>((nodes ?? new List<NodeInfo>()).Where(x => x != null).Select(x => x.InstanceId));

            int pipeOwner = hookupOwners.Count(pipeIds.Contains);
            int pocPointOwner = hookupOwners.Count(pocPointIds.Contains);
            int pocInstanceOwner = hookupOwners.Count(pocInstanceIds.Contains);
            int nodeOwner = hookupOwners.Count(nodeIds.Contains);
            int unmatched = hookupOwners.Count(id =>
                !pipeIds.Contains(id) && !pocPointIds.Contains(id) && !pocInstanceIds.Contains(id) && !nodeIds.Contains(id));

            Log.Information(
                "[S5D hookup audit] db={Db} dynRows={DynRows} hookupOwners={HookupOwners} " +
                "pipeOwner={PipeOwner} pocPointOwner={PocPointOwner} pocInstanceOwner={PocInstanceOwner} " +
                "nodeOwner={NodeOwner} unmatched={Unmatched}",
                dbName ?? "",
                dyn == null ? 0 : dyn.Count,
                hookupOwners.Count,
                pipeOwner,
                pocPointOwner,
                pocInstanceOwner,
                nodeOwner,
                unmatched);
        }

        private static async Task<List<T>> QueryStep<T>(IDbConnection connection, string dbName, string step, string sql)
        {
            Log.Information("[S5D] {Db} 단계 {Step} 조회 시작", dbName ?? "", step);
            try
            {
                var rows = (await connection.QueryAsync<T>(
                    new CommandDefinition(sql, commandTimeout: CommandTimeoutSeconds)).ConfigureAwait(false)).ToList();
                Log.Information("[S5D] {Db} 단계 {Step} 조회 {Count}행", dbName ?? "", step, rows.Count);
                return rows;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "S5D 캐시 단계 " + step + " (" + (dbName ?? "") + ") 조회에 실패했다. " + ex.Message,
                    ex);
            }
        }

        /// <summary>
        /// KeyText가 POC InstanceId(36자 GUID)이면 BDI를 붙인다.
        /// SQL이 키마다 MAX를 이미 골랐다. 대소문자만 다른 키가 둘이면 코드 포인트가 더 큰 값을 남긴다.
        /// </summary>
        private static BdiAttachCounts ApplyNozzleBdi(IList<PocData> pocs, IList<NozzleBdiRow> rows)
        {
            var map = new Dictionary<Guid, string>();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    NozzleBdiRow row = rows[i];
                    if (row == null || string.IsNullOrWhiteSpace(row.BimDesignInfo))
                        continue;
                    ConsiderBdiKey(map, row.KeyText, row.BimDesignInfo.Trim());
                }
            }

            int filled = 0;
            if (pocs != null)
            {
                for (int i = 0; i < pocs.Count; i++)
                {
                    PocData poc = pocs[i];
                    if (poc == null)
                        continue;
                    string bdi;
                    if (!map.TryGetValue(poc.InstanceId, out bdi))
                        continue;
                    poc.BimDesignInfo = bdi;
                    filled++;
                }
            }

            return new BdiAttachCounts { Keys = map.Count, Filled = filled };
        }

        private static void ConsiderBdiKey(Dictionary<Guid, string> map, string keyText, string bdi)
        {
            Guid id;
            if (!TryParseSqlGuid(keyText, out id))
                return;
            string current;
            if (!map.TryGetValue(id, out current) || string.CompareOrdinal(bdi, current) > 0)
                map[id] = bdi;
        }

        /// <summary>SQL CONVERT(nvarchar(36), uniqueidentifier)와 같은 8-4-4-4-12만 받는다.</summary>
        private static bool TryParseSqlGuid(string keyText, out Guid id)
        {
            id = Guid.Empty;
            if (string.IsNullOrWhiteSpace(keyText))
                return false;
            string text = keyText.Trim();
            if (text.Length != 36)
                return false;
            return Guid.TryParseExact(text, "D", out id) && id != Guid.Empty;
        }

        private struct BdiAttachCounts
        {
            public int Keys;
            public int Filled;
        }

        private sealed class NozzleBdiRow
        {
            public string KeyText { get; set; }
            public string BimDesignInfo { get; set; }
        }
    }
}

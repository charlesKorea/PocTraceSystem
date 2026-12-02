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
        public SchemaKind Kind { get { return SchemaKind.S5d; } }

        public async Task<GraphLoadBundle> LoadAsync(IDbConnection connection, string dbName, IProgress<string> progress)
        {
            if (connection == null)
                throw new ArgumentNullException(nameof(connection));
            if (connection.State != ConnectionState.Open)
                connection.Open();

            progress?.Report("   - Fetching Nodes...");
            var nodes = (await connection.QueryAsync<NodeInfo>(SqlQueries.GetSelectNodes(dbName)).ConfigureAwait(false)).ToList();

            progress?.Report("   - Fetching POCs...");
            var pocs = (await connection.QueryAsync<PocData>(SqlQueries.GetSelectPocs(dbName)).ConfigureAwait(false)).ToList();

            progress?.Report("   - Fetching Pipes...");
            var pipes = (await connection.QueryAsync<PipeData>(SqlQueries.GetSelectPipes(dbName)).ConfigureAwait(false)).ToList();
            for (int i = 0; i < pipes.Count; i++)
                pipes[i].EnsureThreeS5dSlots();

            progress?.Report("   - Fetching Takeoffs...");
            var takeoffs = (await connection.QueryAsync<TakeoffData>(SqlQueries.GetSelectTakeoffs(dbName)).ConfigureAwait(false)).ToList();

            progress?.Report("   - Fetching HookupNumbers...");
            var dyn = (await connection.QueryAsync<DynamicPropertiesData>(SqlQueries.GetDynamicPropertiesQuery(dbName)).ConfigureAwait(false)).ToList();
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
    }
}

using System;
using System.Collections.Generic;
using PocTrace.Core.Engine.Cache;
using PocTrace.Core.Engine.Validation;
using PocTrace.Core.Enums;
using PocTrace.Core.Infrastructure;
using PocTrace.Core.Infrastructure.Repositories;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// 설비 Tag로 BIM Group을 찾고, 추적에 나온 객체와 그룹 멤버를 대조한다.
    /// </summary>
    public static class BimGroupConsistency
    {
        public const string SheetName = "Group";

        public static readonly string[] Headers =
        {
            "설비Tag",
            "GroupName",
            "GroupPath",
            "결과",
            "구분",
            "InstanceId",
            "객체종류",
            "객체Tag",
            "객체Name",
            "설명"
        };

        public static List<object[]> BuildRows(IList<TraceResult> details, IGraphCache cache)
        {
            var rows = new List<object[]>();
            if (details == null || details.Count == 0)
                return rows;

            string db = cache != null ? cache.DbName : "";
            BimGroupCacheRepository.LoadResult loaded = null;
            if (!string.IsNullOrEmpty(db))
                loaded = new BimGroupCacheRepository().TryLoad(db);

            var byTag = new Dictionary<string, List<TraceResult>>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            for (int i = 0; i < details.Count; i++)
            {
                TraceResult result = details[i];
                if (result == null || string.IsNullOrWhiteSpace(result.StartEquipmentTag))
                    continue;
                string tag = result.StartEquipmentTag.Trim();
                List<TraceResult> list;
                if (!byTag.TryGetValue(tag, out list))
                {
                    list = new List<TraceResult>();
                    byTag[tag] = list;
                    order.Add(tag);
                }
                list.Add(result);
            }

            for (int i = 0; i < order.Count; i++)
            {
                string tag = order[i];
                AppendEquipment(rows, tag, byTag[tag], cache, loaded);
            }
            return rows;
        }

        /// <summary>설비 Tag의 Group 오류 수량. 상세 오류 행을 세고, 상세가 없으면 요약이 일치가 아닐 때 1.</summary>
        public static int ErrorCount(string tag, IList<object[]> rows)
        {
            if (rows == null || string.IsNullOrWhiteSpace(tag))
                return 0;
            int detailErrors = 0;
            bool summaryBad = false;
            bool sawSummary = false;
            for (int i = 0; i < rows.Count; i++)
            {
                object[] cells = rows[i];
                if (cells == null || cells.Length < 5)
                    continue;
                if (!string.Equals(Convert.ToString(cells[0]), tag, StringComparison.OrdinalIgnoreCase))
                    continue;
                string result = Convert.ToString(cells[3]) ?? "";
                string kind = Convert.ToString(cells[4]) ?? "";
                bool bad = !string.Equals(result, "일치", StringComparison.Ordinal);
                if (string.Equals(kind, "요약", StringComparison.Ordinal))
                {
                    sawSummary = true;
                    if (bad)
                        summaryBad = true;
                }
                else if (bad)
                {
                    detailErrors++;
                }
            }
            if (detailErrors > 0)
                return detailErrors;
            if (sawSummary && summaryBad)
                return 1;
            return 0;
        }

        public static List<BimGroupCheckRow> Evaluate(
            string tag,
            IList<TraceResult> details,
            IGraphCache cache,
            IList<BimGroupRecord> groups,
            IList<BimGroupMemberRecord> members)
        {
            var rows = new List<BimGroupCheckRow>();
            tag = (tag ?? "").Trim();
            if (tag.Length == 0)
                return rows;

            if (groups == null || groups.Count == 0)
            {
                rows.Add(Summary(tag, "", "", "그룹캐시없음", "Admin에서 BIM Group 캐시를 다시 저장해야 한다."));
                return rows;
            }
            if (members == null)
            {
                rows.Add(Summary(tag, "", "", "멤버캐시없음", "BimGroupCache v3 members.bin이 없다. Admin 캐시를 다시 저장해야 한다."));
                return rows;
            }

            Guid startId = Guid.Empty;
            if (details != null)
            {
                for (int i = 0; i < details.Count; i++)
                {
                    if (details[i] != null && details[i].StartNodeGUID != Guid.Empty)
                    {
                        startId = details[i].StartNodeGUID;
                        break;
                    }
                }
            }

            BimGroupRecord group = FindGroup(tag, startId, groups, members);
            if (group == null)
            {
                rows.Add(Summary(tag, "", "", "그룹없음", "설비 Tag와 맞는 BIM Group 이름이 없다."));
                return rows;
            }

            string path = new BimGroupNameIndex(groups).ResolvePath(group.Name) ?? group.Name;
            bool groupNameOk = NameMatches(group.Name, tag);
            var traced = CollectTraced(details, cache);
            var memberIds = new HashSet<Guid>();
            for (int i = 0; i < members.Count; i++)
            {
                BimGroupMemberRecord member = members[i];
                if (member != null && member.GroupId == group.GroupId && member.InstanceId != Guid.Empty)
                    memberIds.Add(member.InstanceId);
            }

            int missing = 0;
            int extra = 0;
            int nameMiss = groupNameOk ? 0 : 1;
            foreach (var pair in traced)
            {
                if (memberIds.Contains(pair.Key))
                    continue;
                missing++;
                rows.Add(Detail(tag, group.Name, path, "누락", pair.Value, "추적 객체"));
            }

            foreach (Guid id in memberIds)
            {
                ObjectHint hint = Describe(cache, id);
                bool inTrace = traced.ContainsKey(id);
                if (!inTrace && hint.InCache)
                {
                    extra++;
                    rows.Add(Detail(tag, group.Name, path, "추가", hint, "그룹에만 있는 캐시 객체"));
                }
                if (hint.Kind == "Equipment" && !string.IsNullOrEmpty(hint.Tag)
                    && !NameMatches(group.Name, hint.Tag) && !NameMatches(tag, hint.Tag))
                {
                    nameMiss++;
                    rows.Add(Detail(tag, group.Name, path, "명칭불일치", hint, "설비 Tag가 그룹 명칭·검수 Tag와 다르다."));
                }
            }

            string verdict = (missing == 0 && extra == 0 && nameMiss == 0) ? "일치" : "불일치";
            string note = "누락 " + missing + ", 추가 " + extra + ", 명칭 " + nameMiss
                + ", 멤버 " + memberIds.Count + ", 추적 " + traced.Count;
            rows.Insert(0, Summary(tag, group.Name, path, verdict, note));
            if (!groupNameOk)
                rows.Insert(1, Summary(tag, group.Name, path, "명칭불일치", "그룹 명칭이 설비 Tag와 다르다."));
            return rows;
        }

        private static void AppendEquipment(
            List<object[]> rows,
            string tag,
            IList<TraceResult> details,
            IGraphCache cache,
            BimGroupCacheRepository.LoadResult loaded)
        {
            IList<BimGroupRecord> groups = null;
            if (loaded != null && loaded.Records != null)
                groups = loaded.Records as IList<BimGroupRecord> ?? new List<BimGroupRecord>(loaded.Records);
            IList<BimGroupMemberRecord> members = null;
            if (loaded != null && loaded.Version >= 3 && loaded.Members != null)
                members = loaded.Members as IList<BimGroupMemberRecord> ?? new List<BimGroupMemberRecord>(loaded.Members);
            List<BimGroupCheckRow> checks = Evaluate(tag, details, cache, groups, members);
            for (int i = 0; i < checks.Count; i++)
                rows.Add(checks[i].ToCells());
        }

        private static BimGroupRecord FindGroup(
            string tag,
            Guid startId,
            IList<BimGroupRecord> groups,
            IList<BimGroupMemberRecord> members)
        {
            BimGroupRecord exact = null;
            BimGroupRecord partial = null;
            for (int i = 0; i < groups.Count; i++)
            {
                BimGroupRecord group = groups[i];
                if (group == null || string.IsNullOrWhiteSpace(group.Name))
                    continue;
                string name = group.Name.Trim();
                if (string.Equals(name, tag, StringComparison.OrdinalIgnoreCase))
                {
                    exact = group;
                    break;
                }
                if (partial == null && NameMatches(name, tag))
                    partial = group;
            }
            if (exact != null)
                return exact;
            if (partial != null)
                return partial;
            if (startId == Guid.Empty || members == null)
                return null;

            Guid groupId = Guid.Empty;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i] != null && members[i].InstanceId == startId)
                {
                    groupId = members[i].GroupId;
                    break;
                }
            }
            if (groupId == Guid.Empty)
                return null;
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i] != null && groups[i].GroupId == groupId)
                    return groups[i];
            }
            return null;
        }

        private static Dictionary<Guid, ObjectHint> CollectTraced(IList<TraceResult> details, IGraphCache cache)
        {
            var map = new Dictionary<Guid, ObjectHint>();
            if (details == null)
                return map;
            for (int i = 0; i < details.Count; i++)
            {
                TraceResult result = details[i];
                if (result == null)
                    continue;
                AddTrace(map, cache, result.StartNodeGUID);
                if (result.TargetNodeGUID != Guid.Empty)
                    AddTrace(map, cache, result.TargetNodeGUID);
                if (result.Steps == null)
                    continue;
                for (int s = 0; s < result.Steps.Count; s++)
                {
                    if (result.Steps[s] != null)
                        AddTrace(map, cache, result.Steps[s].NodeId);
                }
            }
            return map;
        }

        private static void AddTrace(Dictionary<Guid, ObjectHint> map, IGraphCache cache, Guid id)
        {
            if (id == Guid.Empty || map.ContainsKey(id))
                return;
            map[id] = Describe(cache, id);
        }

        private static ObjectHint Describe(IGraphCache cache, Guid id)
        {
            var hint = new ObjectHint { Id = id, Kind = "Unknown", Tag = "", Name = "", InCache = false };
            if (cache == null || id == Guid.Empty)
                return hint;
            NodeInfo node;
            if (cache.TryGetNode(id, out node) && node != null)
            {
                hint.InCache = true;
                hint.Kind = node.Type == NodeType.Equipment ? "Equipment" : node.Type.ToString();
                hint.Tag = node.Tag ?? "";
                hint.Name = node.Name ?? "";
                return hint;
            }
            PipeData pipe;
            if (cache.TryGetPipe(id, out pipe) && pipe != null)
            {
                hint.InCache = true;
                hint.Kind = "Pipe";
                hint.Name = "pipe";
            }
            return hint;
        }

        private static bool NameMatches(string groupOrTag, string tag)
        {
            if (string.IsNullOrWhiteSpace(groupOrTag) || string.IsNullOrWhiteSpace(tag))
                return false;
            if (EquipmentTagMatcher.AreRelated(groupOrTag, tag))
                return true;
            return groupOrTag.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0
                || tag.IndexOf(groupOrTag, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static BimGroupCheckRow Summary(string tag, string group, string path, string result, string note)
        {
            return new BimGroupCheckRow
            {
                Tag = tag,
                GroupName = group ?? "",
                Path = path ?? "",
                Result = result,
                Kind = "요약",
                Note = note ?? ""
            };
        }

        private static BimGroupCheckRow Detail(string tag, string group, string path, string result, ObjectHint hint, string note)
        {
            return new BimGroupCheckRow
            {
                Tag = tag,
                GroupName = group ?? "",
                Path = path ?? "",
                Result = result,
                Kind = "상세",
                InstanceId = hint == null ? "" : hint.Id.ToString(),
                ObjectKind = hint == null ? "" : hint.Kind,
                ObjectTag = hint == null ? "" : hint.Tag,
                ObjectName = hint == null ? "" : hint.Name,
                Note = note ?? ""
            };
        }

        private sealed class ObjectHint
        {
            public Guid Id;
            public string Kind;
            public string Tag;
            public string Name;
            public bool InCache;
        }
    }

    public sealed class BimGroupCheckRow
    {
        public string Tag;
        public string GroupName;
        public string Path;
        public string Result;
        public string Kind;
        public string InstanceId;
        public string ObjectKind;
        public string ObjectTag;
        public string ObjectName;
        public string Note;

        public object[] ToCells()
        {
            return new object[]
            {
                Tag ?? "",
                GroupName ?? "",
                Path ?? "",
                Result ?? "",
                Kind ?? "",
                InstanceId ?? "",
                ObjectKind ?? "",
                ObjectTag ?? "",
                ObjectName ?? "",
                Note ?? ""
            };
        }
    }
}

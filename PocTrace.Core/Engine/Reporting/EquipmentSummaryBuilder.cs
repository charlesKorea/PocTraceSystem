using System;
using System.Collections.Generic;
using System.Linq;
using PocTrace.Core.Engine;
using PocTrace.Core.Enums;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.Reporting
{
    /// <summary>
    /// TraceResult 목록을 설비(Tag) 단위 <see cref="EquipmentTraceSummary"/>로 집계하는 공통 빌더.
    ///
    /// [Refactor] 기존에 아래 3곳에 거의 동일하게 중복되어 있던 집계 로직을 단일화한 것이다.
    ///   - PocTrace.UI  : MainViewModel.GenerateSummaries / MainViewModel.GetGroupedSummaries
    ///   - PocTrace.Admin: DailyTraceJob.GenerateSummariesForExcel
    /// 상태별 카운트(CAP/EMP/EQP/ING/NOZ/TOF)와 작업자 정보(가장 많이 작업한 사람 기준)를 항상 채운다.
    /// (호출부가 사용하지 않는 필드까지 채워도 부작용이 없으며, 동작을 보존한다.)
    /// </summary>
    public static class EquipmentSummaryBuilder
    {
        /// <summary>기존 코드에서 mm → m 변환에 사용하던 계수.</summary>
        public const double MillimetersPerMeter = 1000.0;

        /// <summary>
        /// 설비 태그(<see cref="TraceResult.StartEquipmentTag"/>) 기준으로 그룹핑하여 요약을 생성한다.
        /// </summary>
        /// <param name="results">추적 결과 목록</param>
        /// <param name="lengthDivisor">
        /// <see cref="EquipmentTraceSummary.TotalLength"/>에 적용할 나눗셈 계수.
        /// 1.0 = 원본(mm) 합계, 1000.0(기본) = m 단위 변환. (0 이하이면 나누지 않음)
        /// </param>
        public static List<EquipmentTraceSummary> Build(
            IEnumerable<TraceResult> results,
            double lengthDivisor = MillimetersPerMeter)
        {
            var list = new List<EquipmentTraceSummary>();
            if (results == null)
                return list;

            var grouped = results
                .Where(r => !string.IsNullOrEmpty(r.StartEquipmentTag))
                .GroupBy(r => r.StartEquipmentTag);

            foreach (var group in grouped)
            {
                var first = group.First();

                // 설비 수량 (Tag 내 Unique GUID 수)
                int equipCount = group.Select(r => r.StartNodeGUID).Distinct().Count();

                // Issue Count 합산 (CheckResult(PASS/FAIL)는 CountERR로 자동 계산됨)
                long totalFailCount = group.Sum(r => r.FailCount);

                // 상태(EndType)별 카운트
                var statusCounts = group.GroupBy(r => r.EndType)
                                        .ToDictionary(g => g.Key, g => g.Count());

                var worker = ExtractWorkerInfo(group);

                double totalLength = group.Sum(r => r.TotalLength);
                if (lengthDivisor > 0)
                    totalLength = totalLength / lengthDivisor;

                string placement = SharedPlacement(group);
                int pocCount = group.Select(r => r.StartPocId).Distinct().Count();
                // 미배치/미설계는 Guid.Empty·StartPocId 기본값이 Distinct=1로 잡히지 않게 0으로 둔다.
                if (placement == BatchPlacement.Unplaced || placement == BatchPlacement.Undesigned)
                {
                    equipCount = 0;
                    pocCount = 0;
                }

                list.Add(new EquipmentTraceSummary
                {
                    EquipmentTag = group.Key,
                    EquipmentName = first.StartNodeName ?? "Unknown",
                    EquipmentGuid = first.StartNodeGUID.ToString(), // 대표 GUID
                    Placement = placement,

                    EquipmentCount = equipCount,
                    CountERR = totalFailCount,

                    DerivedBranchCount = group.Count(),
                    TotalPocCount = pocCount,

                    TotalLength = totalLength,
                    TotalHopCount = group.Sum(r => r.HopCountDisplay),

                    CountCAP = statusCounts.TryGetValue(EndPointType.Cap, out var cap) ? cap : 0,
                    CountEMP = statusCounts.TryGetValue(EndPointType.Empty, out var emp) ? emp : 0,
                    CountEQP = statusCounts.TryGetValue(EndPointType.Equipment, out var eqp) ? eqp : 0,
                    CountING = statusCounts.TryGetValue(EndPointType.Broken, out var ing) ? ing : 0,
                    CountNOZ = statusCounts.TryGetValue(EndPointType.Nozzle, out var noz) ? noz : 0,
                    CountTOF = statusCounts.TryGetValue(EndPointType.Takeoff, out var tof) ? tof : 0,

                    LatestOpTime = worker.OpTime,
                    LatestUserName = worker.UserName,
                    LatestCompanyName = worker.CompanyName,
                    Names = placement == BatchPlacement.Unplaced || placement == BatchPlacement.Undesigned
                        ? new List<EquipmentNamePart>()
                        : BuildNameParts(group, lengthDivisor)
                });
            }

            return list;
        }

        private static List<EquipmentNamePart> BuildNameParts(IEnumerable<TraceResult> group, double lengthDivisor)
        {
            var parts = new List<EquipmentNamePart>();
            var byName = group
                .GroupBy(r => new
                {
                    Name = r.StartNodeName ?? "",
                    Division = r.StartNodeDivision ?? "",
                    Sub1 = r.StartNodeSubDivision1 ?? "",
                    Sub2 = r.StartNodeSubDivision2 ?? ""
                })
                .OrderBy(g => g.Key.Name)
                .ThenBy(g => g.Key.Division);
            foreach (var equip in byName)
            {
                double length = equip.Sum(r => r.TotalLength);
                if (lengthDivisor > 0)
                    length = length / lengthDivisor;
                parts.Add(new EquipmentNamePart
                {
                    Name = equip.Key.Name,
                    Division = equip.Key.Division,
                    Subdivision1 = equip.Key.Sub1,
                    Subdivision2 = equip.Key.Sub2,
                    PocCount = equip.Select(r => r.StartPocId).Distinct().Count(),
                    ErrorPocCount = equip.Where(r => r.FailCount > 0).Select(r => r.StartPocId).Distinct().Count(),
                    LengthM = Math.Round(length, 1)
                });
            }
            return parts;
        }

        private static string SharedPlacement(IEnumerable<TraceResult> group)
        {
            string label = null;
            foreach (var row in group)
            {
                if (string.IsNullOrEmpty(row.ResultLabel))
                    return null;
                if (label == null)
                    label = row.ResultLabel;
                else if (!string.Equals(label, row.ResultLabel, StringComparison.Ordinal))
                    return null;
            }
            if (label == BatchPlacement.Unplaced || label == BatchPlacement.Undesigned)
                return label;
            return null;
        }

        /// <summary>Summary Worker·Company와 같은 대표 작업자를 `worker(company)`로 쓴다. 회사가 비면 `worker(-)`.</summary>
        public static string DesignerOwnerLabel(IEnumerable<TraceResult> group)
        {
            var worker = ExtractWorkerInfo(group ?? new TraceResult[0]);
            string name = worker.UserName ?? "";
            string company = string.IsNullOrWhiteSpace(worker.CompanyName) ? "-" : worker.CompanyName.Trim();
            return name + "(" + company + ")";
        }

        /// <summary>
        /// 그룹 내 모든 Steps에서 배관(Pipe) 작업자 정보를 모아, 가장 많이 작업한 사람 기준으로 대표값을 추출한다.
        /// </summary>
        private static (string OpTime, string UserName, string CompanyName) ExtractWorkerInfo(
            IEnumerable<TraceResult> group)
        {
            var pipeSteps = group
                .Where(r => r.Steps != null)
                .SelectMany(r => r.Steps)
                .Where(s => s.NodeType != null
                            && s.NodeType.Contains("Pipe")
                            && s.OpTime.HasValue
                            && !string.IsNullOrEmpty(s.UserName))
                .ToList();

            if (!pipeSteps.Any())
                return (string.Empty, string.Empty, string.Empty);

            var top = pipeSteps
                .GroupBy(s => s.UserName)
                .Select(g => new
                {
                    UserName = g.Key,
                    CompanyName = g.First().CompanyName,
                    WorkCount = g.Count(),
                    LastOpTime = g.Max(s => s.OpTime)
                })
                .OrderByDescending(x => x.WorkCount)
                .FirstOrDefault();

            if (top == null)
                return (string.Empty, string.Empty, string.Empty);

            return (
                top.LastOpTime?.ToString("yyyy-MM-dd") ?? string.Empty,
                top.UserName ?? string.Empty,
                top.CompanyName ?? string.Empty);
        }
    }
}

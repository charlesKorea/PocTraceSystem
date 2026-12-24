using System;

using PocTrace.Core.Enums;

namespace PocTrace.Core.Models
{
    public class TakeoffData
    {
        // [Key] Pipe.Outlet과 매칭될 ID (TakeoffID)
        public Guid TakeoffId { get; set; }
        public string Tag { get; set; }
        public string ConnectionTag { get; set; }
        /// <summary>Takeoff POC id. tag와 connection tag의 owner.</summary>
        public Guid PocId { get; set; }
        /// <summary>하류로 이어 걷는 배관. 엑셀 pipe number의 기준이 아니다.</summary>
        public Guid PipeId { get; set; }
        /// <summary>Takeoff POC의 connected poc를 한 번만 따라간 뒤 그 owner인 duct pipe id.</summary>
        public Guid DuctPipeId { get; set; }
        /// <summary>
        /// Takeoff(17301768) 양끝 중 일반 훅업 배관 id들.
        /// DDW에서 날배관 쪽 진입 시 스텁 TOF로 끝내지 않고 이어서 걸을 때 쓴다.
        /// </summary>
        public Guid[] OrdinaryPipeIds { get; set; }
        /// <summary>
        /// Takeoff 구경 mm. S5D는 TakeoffLog.diameter(m)×1000을 반올림.
        /// DDW는 Takeoff POC의 TB_POCINSTANCES.DIAMETER(mm). 캐시 v19+. v18 이하는 0.
        /// </summary>
        public double Size { get; set; }

        public TakeoffData() { }
    }
}
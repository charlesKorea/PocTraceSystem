using System;

namespace PocTrace.Core.Models
{
    /// <summary>
    /// TB_UTILITY_COMPATIBLE 한 행. Utility_id_a ↔ Utility_id_b 를 서로 맵핑된 UT로 본다.
    /// GraphCache v18 utcompat.bin. 이름은 TB_UTILITIES 조인 결과.
    /// </summary>
    public sealed class UtilityCompatiblePair
    {
        public Guid UtilityIdA { get; set; }
        public Guid UtilityIdB { get; set; }
        public string UtilityNameA { get; set; }
        public string UtilityNameB { get; set; }
    }
}

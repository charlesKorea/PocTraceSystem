using System;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// 일배치 설비 범위. x1·x2·x2_2·x2_m이 같은 규칙을 쓴다.
    /// Sub1 1·2·3·4는 같은 EQP ID(Tag)이고, 6·7은 그 그룹과 별개다.
    /// Tag 목록은 1-과 6-만 뽑고, 그 Tag의 POC는 Sub1 1-부터 7-까지 찾는다.
    /// </summary>
    public static class EquipmentSub1Scope
    {
        public static bool IsDailyTagSource(string sub1)
        {
            return HasDigitPrefix(sub1, '1') || HasDigitPrefix(sub1, '6');
        }

        /// <summary>Subdivision1이 6-으로 시작하면 GCS다. 9대공정 모수에서 뺀다.</summary>
        public static bool IsGcs(string sub1)
        {
            return HasDigitPrefix(sub1, '6');
        }

        public static bool IsPocLookup(string sub1)
        {
            string name = (sub1 ?? "").Trim();
            if (name.Length < 2 || name[1] != '-')
                return false;
            char digit = name[0];
            return digit >= '1' && digit <= '7';
        }

        private static bool HasDigitPrefix(string sub1, char digit)
        {
            string name = (sub1 ?? "").Trim();
            return name.Length >= 2 && name[0] == digit && name[1] == '-';
        }
    }
}

using System;

namespace PocTrace.Core.Engine.SpareNozzle
{
    /// <summary>
    /// Phase 2: Z(mm) 밴드 층 분류. Floor DB 열이 없으므로 ESTIMATED.
    /// FloorBandConfig를 감싸 분석 서비스가 동일 진입점을 쓰게 한다.
    /// </summary>
    public sealed class FloorClassificationService
    {
        private readonly FloorBandConfig _config;

        public FloorClassificationService(FloorBandConfig config = null)
        {
            _config = config ?? FloorBandConfig.Current();
        }

        public FloorBandConfig Config
        {
            get { return _config; }
        }

        public string Source
        {
            get { return _config.Source; }
        }

        public string Confidence
        {
            get { return _config.Confidence; }
        }

        public double WarningMarginRatio
        {
            get { return _config.WarningMarginRatio; }
        }

        public string Classify(double zMm, out bool uncertain)
        {
            return _config.Classify(zMm, out uncertain);
        }

        /// <summary>1F↔3F만 불가. 동일층·인접층(1–2, 2–3) 허용.</summary>
        public bool AreFloorsMappable(string floorA, string floorB)
        {
            return FloorBandConfig.AreFloorsMappable(floorA, floorB);
        }
    }
}

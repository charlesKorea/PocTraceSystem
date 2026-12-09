namespace PocTrace.Core.Models
{
    /// <summary>TB_SPACE 구역. GraphCache v16 spaces.bin. 좌표·크기 단위 mm.</summary>
    public sealed class SpaceZone
    {
        public string SpaceName { get; set; }
        public double PositionX { get; set; }
        public double PositionY { get; set; }
        public double PositionZ { get; set; }
        public double SizeX { get; set; }
        public double SizeY { get; set; }
        public double SizeZ { get; set; }
    }
}

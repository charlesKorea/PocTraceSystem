namespace PocTrace.Core.Infrastructure
{
    /// <summary>
    /// GraphCache와 분리된 tb_space 구역 sidecar.
    /// JSON 목록. GraphCache manifest 버전을 올리지 않는다.
    /// </summary>
    public static class SpaceCacheConstants
    {
        public const int CurrentVersion = 1;
        public const string SpacesFileName = "spaces.json";
        public const string ManifestFileName = "manifest.txt";
    }
}

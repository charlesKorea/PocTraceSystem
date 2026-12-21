using System;

namespace PocTrace.Core.Infrastructure
{
    /// <summary>BIM Group 멤버 1건. sidecar v3 members.bin.</summary>
    public sealed class BimGroupMemberRecord
    {
        public Guid GroupId { get; set; }
        public Guid InstanceId { get; set; }
    }
}

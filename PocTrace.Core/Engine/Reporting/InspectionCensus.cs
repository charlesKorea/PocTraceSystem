using System.Collections.Generic;
using PocTrace.Core.Models;

namespace PocTrace.Core.Engine.Reporting
{
  /// <summary>
  /// index 검수 설비 모수. Tag는 EQPID 호기, Instance는 같은 Tag에 묶인 물리 설비 수.
  /// </summary>
  public sealed class InspectionCensus
  {
    public int TagCount { get; set; }
    public int InstanceCount { get; set; }
    public int NineTagCount { get; set; }
    public int GcsTagCount { get; set; }
    public int InfraTagCount { get; set; }
    public int PocCount { get; set; }

    public static InspectionCensus FromEquipments(IList<EquipmentSummaryDto> equipments)
    {
      var census = new InspectionCensus();
      if (equipments == null)
        return census;

      for (int i = 0; i < equipments.Count; i++)
      {
        var eq = equipments[i];
        if (eq == null) continue;
        census.TagCount++;
        int qty = eq.EqpQty > 0 ? eq.EqpQty : 1;
        census.InstanceCount += qty;
        if (PocTrace.Core.Infrastructure.EquipmentSub1Scope.IsGcs(eq.Sub1))
          census.GcsTagCount++;
        else if (FabProcessClassifier.IsNineProcess(eq.Process, eq.Tag, eq.MainName))
          census.NineTagCount++;
        else
          census.InfraTagCount++;
        census.PocCount += eq.TotalPoc;
      }
      return census;
    }
  }
}

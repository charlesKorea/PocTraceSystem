using System;
using System.Collections.Generic;

namespace PocTrace.Core.Engine.Reporting
{
  /// <summary>
  /// Daily Report 9대 공정 분류. Templates/assets/js/poc-charts.js 의 fabProcessOf 와 같은 규칙.
  /// 9대에 안 들어가면 빈 문자열이고, 그 Tag는 Infra 모수로 센다.
  /// </summary>
  public static class FabProcessClassifier
  {
    public static readonly string[] NineProcesses =
    {
      "PHOTO", "ETCH", "DIFF", "CVD", "METAL", "CMP", "IMP", "CLN", "MI"
    };

    private static readonly Dictionary<string, string> ProcessAlias =
      new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
      {
        { "PHOTO", "PHOTO" }, { "PHO", "PHOTO" },
        { "ETCH", "ETCH" },
        { "DIFF", "DIFF" },
        { "CVD", "CVD" },
        { "METAL", "METAL" },
        { "CMP", "CMP" },
        { "IMP", "IMP" }, { "IMPLANT", "IMP" },
        { "CLN", "CLN" }, { "CLEAN", "CLN" },
        { "MI", "MI" }, { "METRO", "MI" }
      };

    private static readonly string[] TagKeys =
    {
      "PHOTO", "ETCH", "DIFF", "CVD", "METAL", "CMP", "CLEAN", "CLN", "IMPLANT", "IMP", "METRO"
    };

    private static readonly Dictionary<char, string> TagLetter =
      new Dictionary<char, string>
      {
        { 'D', "DIFF" }, { 'E', "ETCH" }, { 'I', "IMP" }, { 'S', "METAL" },
        { 'T', "CVD" }, { 'M', "MI" }, { 'W', "CLN" }, { 'P', "PHOTO" }, { 'C', "CMP" }
      };

    public static string Classify(string process, string tag, string mainName)
    {
      string proc = (process ?? string.Empty).Trim();
      string aliased;
      if (proc.Length > 0 && ProcessAlias.TryGetValue(proc, out aliased))
        return aliased;

      string hay = !string.IsNullOrWhiteSpace(tag) ? tag : (mainName ?? string.Empty);
      hay = hay.ToUpperInvariant();
      for (int i = 0; i < TagKeys.Length; i++)
      {
        if (hay.IndexOf(TagKeys[i], StringComparison.Ordinal) >= 0)
        {
          string mapped;
          if (ProcessAlias.TryGetValue(TagKeys[i], out mapped))
            return mapped;
          return TagKeys[i];
        }
      }

      if (hay.Length == 0)
        return string.Empty;
      string letter;
      return TagLetter.TryGetValue(hay[0], out letter) ? letter : string.Empty;
    }

    public static bool IsNineProcess(string process, string tag, string mainName)
    {
      string fab = Classify(process, tag, mainName);
      for (int i = 0; i < NineProcesses.Length; i++)
      {
        if (string.Equals(NineProcesses[i], fab, StringComparison.Ordinal))
          return true;
      }
      return false;
    }
  }
}

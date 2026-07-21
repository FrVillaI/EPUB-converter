using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using EpubConverter.Core.Models;

namespace EpubConverter.Core.Services;

public record DetectedChapter(string Title, int PageNumber, double Confidence, string Strategy);

public partial class ChapterDetectorService
{
    private readonly ChapterStrategies _strategies;

    private static readonly string[] Keywords =
    [
        "capítulo", "capitulo", "chapter", "prólogo", "prologo", "epilogo", "epílogo",
        "introducción", "introduccion", "parte", "sección", "seccion", "bonus", "interludio",
        "intermedio", "fin", "inicio", "apertura", "cierre"
    ];

    private static readonly Regex DecoratedRx = new(@"^[\[\]【】〔〕《》~\*\-=_#]{1,4}.+[\[\]【】〔〕《》~\*\-=_#]{1,4}$", RegexOptions.Compiled);
    private static readonly Regex NumberedRx = new(@"^(\d{1,3}[\.\-\)]\s+\S|[IVXLCDM]{1,6}[\.\-\)]\s+\S)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex EndPunctRx = new(@"[\.!?;:,……]$", RegexOptions.Compiled);

    public ChapterDetectorService(ChapterStrategies strategies)
    {
        _strategies = strategies;
    }

    public List<DetectedChapter> DetectFromLines(List<(string Text, int Page)> lines)
    {
        var results = new List<DetectedChapter>();
        var seen = new HashSet<int>();

        for (int i = 0; i < lines.Count; i++)
        {
            var (text, page) = lines[i];
            if (seen.Contains(page)) continue;
            if (text.Length > 120) continue;

            var strategies = new List<string>();
            double confidence = 0;

            bool prevBlank = i == 0 || string.IsNullOrWhiteSpace(lines[i - 1].Text);
            bool nextBlank = i == lines.Count - 1 || string.IsNullOrWhiteSpace(lines[i + 1].Text);
            bool isolated = prevBlank && nextBlank;
            bool isShort = text.Length <= 60;
            bool hasEndPunct = EndPunctRx.IsMatch(text);
            bool isUpper = text == text.ToUpperInvariant() && text.Any(char.IsLetter);
            bool hasKeyword = Keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
            bool isDecorated = DecoratedRx.IsMatch(text);
            bool isNumbered = NumberedRx.IsMatch(text);

            if (_strategies.AllCaps && isUpper)
            {
                strategies.Add("all_caps");
                confidence += 0.6;
            }
            if (_strategies.Keywords && hasKeyword)
            {
                strategies.Add("keywords");
                confidence += 0.4;
            }
            if (_strategies.Numbered && isNumbered)
            {
                strategies.Add("numbered");
                confidence += 0.35;
            }
            if (_strategies.Decorated && isDecorated)
            {
                strategies.Add("decorated");
                confidence += 0.4;
            }
            if (_strategies.ShortIsolated && isolated && isShort)
            {
                strategies.Add("short_isolated");
                confidence += 0.25;
            }
            if (_strategies.NoPunct && !hasEndPunct && isShort)
            {
                strategies.Add("no_punct");
                confidence += 0.15;
            }

            confidence = Math.Min(confidence, 1.0);

            if (strategies.Count > 0 && confidence >= 0.6)
            {
                results.Add(new DetectedChapter(text, page, confidence, string.Join("+", strategies)));
                seen.Add(page);
            }
        }

        return results.OrderBy(c => c.PageNumber).ToList();
    }
}

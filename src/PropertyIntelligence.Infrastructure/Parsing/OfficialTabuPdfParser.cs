using System.Globalization;
using System.Text.RegularExpressions;
using PropertyIntelligence.Application;
using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.LandRegistry;
using PropertyIntelligence.Domain.Facts;

namespace PropertyIntelligence.Infrastructure.Parsing;

public sealed class OfficialTabuPdfParser : IOfficialTabuPdfParser
{
    public const string Id = "OfficialTabuPdfParser";
    public const string Version = "1.2";

    private static readonly Regex Fraction = new(@"^\d+/\d+$", RegexOptions.Compiled);
    private static readonly Regex Number = new(@"^\d+(?:\.\d+)?$", RegexOptions.Compiled);
    private static readonly Regex ExtraWhitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex DateToken = new(@"^\d{1,2}/\d{1,2}/\d{2,4}$", RegexOptions.Compiled);
    private static readonly Regex DeedToken = new(@"^\d+/\d+(?:/\d+)?$", RegexOptions.Compiled);
    private static readonly string[] MortgageStopLabels =
    [
        "בעלויות", "הערות", "זיקות הנאה", "זיקות", "הגבלות", "צווים", "רשויות",
        "תקנון", "תיאור הנכס", "סוף נתונים", "הרכוש המשותף", "שטר יוצר"
    ];
    private static readonly string[] EasementStopLabels =
    [
        "בעלויות", "הערות", "משכנתאות", "משכנתא", "הגבלות", "צווים", "רשויות",
        "תקנון", "תיאור הנכס", "סוף נתונים", "הרכוש המשותף", "שטר יוצר"
    ];
    private static readonly string[] RemarkStopLabels =
    [
        "בעלויות", "זיקות הנאה", "זיקות", "משכנתאות", "משכנתא", "הגבלות", "צווים", "רשויות",
        "תקנון", "תיאור הנכס", "סוף נתונים", "הרכוש המשותף", "שטר יוצר"
    ];

    public string ParserId => Id;
    public string ParserVersion => Version;

    public ParsedLandRegistryExtract Parse(PdfDocumentContent document)
    {
        if (document.Pages.Count == 0)
        {
            throw new UnprocessableException("ParseFailed", "The land-registry PDF has no extractable pages.");
        }

        var blocks = document.Pages.SelectMany(p => p.TextBlocks).ToArray();
        if (blocks.Length == 0)
        {
            throw new UnprocessableException("ParseFailed", "The land-registry PDF has no extractable text.");
        }

        var visualHebrew = DetectVisualHebrew(blocks);
        var logicalBlocks = blocks.Select(b => b with { Text = ToLogicalHebrew(b.Text, visualHebrew) }).ToArray();
        var lines = GroupLines(logicalBlocks);
        var identity = ReadCadastralIdentity(lines);
        var unit = ReadUnit(lines);
        var ownership = ReadOwnership(lines);
        var text = string.Join(" ", logicalBlocks.Select(b => Normalize(b.Text)));

        return new ParsedLandRegistryExtract(
            identity,
            unit,
            ownership,
            ReadMortgages(lines),
            SectionFromHeading(text, ["הגבלות", "הגבלה"], "restrictions"),
            SectionFromHeading(text, ["צווים", "צו בית"], "orders"),
            ReadEasements(lines),
            ReadRemarks(lines),
            new ParsedLandRegistryDocumentMetadata(
                ReadRegistryOffice(lines),
                ReadExtractType(text),
                DateTimeOffset.UnixEpoch,
                ParserId,
                ParserVersion));
    }

    internal static ParsedCadastralIdentity ReadCadastralIdentity(IReadOnlyList<LayoutLine> lines)
    {
        var subParcel = ReadValueLeftOfLabel(lines, "תת חלקה");
        var parcel = ReadValueLeftOfLabel(lines, "חלקה", skipWhenLabelIs: "תת חלקה");
        var gush = ReadValueLeftOfLabel(lines, "גוש");
        if (subParcel is null || parcel is null || gush is null
            || !Number.IsMatch(subParcel) || !Number.IsMatch(parcel) || !Number.IsMatch(gush))
        {
            throw new UnprocessableException("ParseFailed", "The land-registry PDF cadastral identity could not be parsed.");
        }

        return new ParsedCadastralIdentity(gush, parcel, subParcel);
    }

    internal static ParsedSection<ParsedUnitCharacteristics> ReadUnit(IReadOnlyList<LayoutLine> lines)
    {
        var header = lines.FirstOrDefault(l =>
            ContainsLabel(l, "תיאור דירה") || ContainsLabel(l, "החלק ברכוש המשותף"));
        if (header is null)
        {
            return ParsedSection<ParsedUnitCharacteristics>.NotParsed("Unit header row was not found.");
        }

        var values = NextLineBelow(lines, header);
        if (values is null)
        {
            return ParsedSection<ParsedUnitCharacteristics>.NotParsed("Unit value row was not found.");
        }

        var area = ParseDecimal(ValueUnder(header, values, "שטח במ\"ר") ?? ValueUnder(header, values, "שטח במ״ר"));
        var floor = ValueUnder(header, values, "תיאור קומה");
        var description = ValueUnder(header, values, "תיאור דירה");
        var common = ParseShare(ValueUnder(header, values, "החלק ברכוש המשותף"));
        if (area is null && string.IsNullOrWhiteSpace(floor) && string.IsNullOrWhiteSpace(description) && common is null)
        {
            return ParsedSection<ParsedUnitCharacteristics>.NotParsed("Unit values were not safely identifiable.");
        }

        return ParsedSection<ParsedUnitCharacteristics>.Parsed(new ParsedUnitCharacteristics(area, floor, description, common));
    }

    internal static ParsedSection<ParsedOwnership> ReadOwnership(IReadOnlyList<LayoutLine> lines)
    {
        var start = lines.FirstOrDefault(l => ContainsLabel(l, "בעלויות") || ContainsLabel(l, "הבעלים"));
        if (start is null)
        {
            return ParsedSection<ParsedOwnership>.NotParsed("Ownership heading was not found.");
        }

        var section = LinesUntil(lines, start, ["זיקות", "הערות", "רשויות", "משכנתא", "תקנון", "הגבלות", "צווים"]);
        var entirety = section.SelectMany(l => l.Blocks).Any(b => TokenEquals(b.Text, "בשלמות"));
        OwnershipShare? share = entirety ? OwnershipShare.Create(1, 1) : null;
        if (share is null)
        {
            var shareText = section.SelectMany(l => l.Blocks)
                .Select(b => Normalize(b.Text))
                .FirstOrDefault(t => Fraction.IsMatch(t) && t != ValueUnderUnitShare(lines));
            share = ParseShare(shareText);
        }

        var ownerLine = NextLineBelow(section, section.FirstOrDefault(l => ContainsLabel(l, "הבעלים")) ?? start);
        string? displayName = null;
        var hasId = false;
        if (ownerLine is not null)
        {
            var tokens = ownerLine.Blocks.Select(b => Normalize(b.Text)).Where(t => t.Length > 0).ToArray();
            hasId = tokens.Any(LandRegistryPdfValidator.LooksLikeIdentityNumber);
            displayName = string.Join(" ", tokens.Where(t =>
                !LandRegistryPdfValidator.LooksLikeIdentityNumber(t)
                && !IsOwnerLabel(t)
                && t != "בשלמות"
                && !TokenEquals(t, "בשלמות")
                && !Fraction.IsMatch(t)));
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = null;
            }
        }

        if (share is null || displayName is null)
        {
            return ParsedSection<ParsedOwnership>.NotParsed("Ownership share or owner entry could not be safely parsed.");
        }

        return ParsedSection<ParsedOwnership>.Parsed(new ParsedOwnership(
            [new ParsedOwnerEntry(displayName, hasId, share)],
            share,
            entirety));
    }

    internal static ParsedSection<IReadOnlyList<ParsedMortgageRecord>> ReadMortgages(IReadOnlyList<LayoutLine> lines)
    {
        var heading = lines.FirstOrDefault(IsMortgageHeading);
        if (heading is null)
        {
            return ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.NotParsed("The mortgages section heading was not found.");
        }

        var body = SectionBody(lines, heading, MortgageStopLabels);
        var content = body.Skip(1).Where(l => !IsPageChrome(l)).ToArray();
        var header = content.FirstOrDefault(IsMortgageTableHeader);
        if (header is null)
        {
            return ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.NotParsed("The mortgages section heading was found without an interpretable table header.");
        }

        var rows = new List<ParsedMortgageRecord>();
        foreach (var line in content.SkipWhile(l => !ReferenceEquals(l, header)).Skip(1))
        {
            if (IsSectionStop(line, MortgageStopLabels) || IsMortgageHeading(line) || IsMortgageTableHeader(line))
            {
                continue;
            }

            if (!TryReadMortgageRow(header, line, out var record, out var malformed, out var continuation))
            {
                if (malformed)
                {
                    return ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.NotParsed("The mortgages section contains a row that could not be completely interpreted.");
                }

                continue;
            }

            if (continuation)
            {
                if (rows.Count == 0)
                {
                    return ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.NotParsed("The mortgages section contains a row that could not be completely interpreted.");
                }

                rows[^1] = MergeContinuation(rows[^1], record!);
                continue;
            }

            rows.Add(record!);
        }

        if (rows.Count == 0)
        {
            return ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.Empty(
                "Mortgage table headers were identified and no registered mortgage rows were present.");
        }

        return ParsedSection<IReadOnlyList<ParsedMortgageRecord>>.Parsed(rows);
    }

    internal static ParsedSection<IReadOnlyList<ParsedEasementRecord>> ReadEasements(IReadOnlyList<LayoutLine> lines)
    {
        var heading = lines.FirstOrDefault(IsEasementHeading);
        if (heading is null)
        {
            return ParsedSection<IReadOnlyList<ParsedEasementRecord>>.NotParsed("The easements section heading was not found.");
        }

        var body = SectionBody(lines, heading, EasementStopLabels);
        var content = body.Skip(1).Where(l => !IsPageChrome(l)).ToArray();
        var header = content.FirstOrDefault(IsEasementTableHeader);
        if (header is null)
        {
            return ParsedSection<IReadOnlyList<ParsedEasementRecord>>.NotParsed("The easements section heading was found without an interpretable table header.");
        }

        var rows = new List<ParsedEasementRecord>();
        foreach (var line in content.SkipWhile(l => !ReferenceEquals(l, header)).Skip(1))
        {
            if (IsSectionStop(line, EasementStopLabels) || IsEasementHeading(line) || IsEasementTableHeader(line))
            {
                continue;
            }

            if (!TryReadEasementRow(header, line, out var record, out var malformed, out var continuation))
            {
                if (malformed)
                {
                    return ParsedSection<IReadOnlyList<ParsedEasementRecord>>.NotParsed("The easements section contains a row that could not be completely interpreted.");
                }

                if (rows.Count > 0 && LineTokenCount(line) > 0)
                {
                    rows[^1] = MergeEasementContinuation(
                        rows[^1],
                        new ParsedEasementRecord(null, null, null, null, null, ReferencedLocationFrom(line)),
                        LineTextLogical(line));
                }

                continue;
            }

            if (continuation)
            {
                if (rows.Count == 0)
                {
                    return ParsedSection<IReadOnlyList<ParsedEasementRecord>>.NotParsed("The easements section contains a row that could not be completely interpreted.");
                }

                rows[^1] = MergeEasementContinuation(
                    rows[^1],
                    record! with { Description = null },
                    LineTextLogical(line));
                continue;
            }

            rows.Add(record!);
        }

        if (rows.Count == 0)
        {
            return ParsedSection<IReadOnlyList<ParsedEasementRecord>>.NotParsed(
                "The easements heading and headers were found but no complete record row could be interpreted.");
        }

        return ParsedSection<IReadOnlyList<ParsedEasementRecord>>.Parsed(rows);
    }

    internal static ParsedSection<IReadOnlyList<ParsedRemarkRecord>> ReadRemarks(IReadOnlyList<LayoutLine> lines)
    {
        var heading = lines.FirstOrDefault(IsRemarkHeading);
        if (heading is null)
        {
            return ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.NotParsed("The remarks section heading was not found.");
        }

        var body = SectionBody(lines, heading, RemarkStopLabels);
        var content = body.Skip(1).Where(l => !IsPageChrome(l)).ToArray();
        var header = content.FirstOrDefault(IsRemarkTableHeader);
        if (header is null)
        {
            return ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.NotParsed("The remarks section heading was found without an interpretable table header.");
        }

        var rows = new List<ParsedRemarkRecord>();
        foreach (var line in content.SkipWhile(l => !ReferenceEquals(l, header)).Skip(1))
        {
            if (IsSectionStop(line, RemarkStopLabels) || IsRemarkHeading(line) || IsRemarkTableHeader(line))
            {
                continue;
            }

            if (!TryReadRemarkRow(header, line, out var record, out var malformed, out var continuation))
            {
                if (malformed)
                {
                    return ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.NotParsed("The remarks section contains a row that could not be completely interpreted.");
                }

                if (rows.Count > 0 && LineTokenCount(line) > 0)
                {
                    rows[^1] = MergeRemarkContinuation(
                        rows[^1],
                        new ParsedRemarkRecord(null, null, null, null, null),
                        LineTextLogical(line));
                }

                continue;
            }

            if (continuation)
            {
                if (rows.Count == 0)
                {
                    return ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.NotParsed("The remarks section contains a row that could not be completely interpreted.");
                }

                rows[^1] = MergeRemarkContinuation(
                    rows[^1],
                    record! with { Description = null, Nature = null, Beneficiary = null },
                    LineTextLogical(line));
                continue;
            }

            rows.Add(record!);
        }

        if (rows.Count == 0)
        {
            return ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.NotParsed(
                "The remarks heading and headers were found but no complete record row could be interpreted.");
        }

        return ParsedSection<IReadOnlyList<ParsedRemarkRecord>>.Parsed(rows);
    }

    public sealed record LayoutLine(int PageNumber, double CenterY, IReadOnlyList<PdfTextBlock> Blocks);

    internal static IReadOnlyList<LayoutLine> GroupLines(IReadOnlyList<PdfTextBlock> blocks)
    {
        var lines = new List<LayoutLine>();
        foreach (var pageGroup in blocks.GroupBy(b => b.PageNumber))
        {
            var remaining = pageGroup.OrderByDescending(b => b.CenterY).ThenBy(b => b.X).ToList();
            while (remaining.Count > 0)
            {
                var seed = remaining[0];
                var members = remaining.Where(b => Math.Abs(b.CenterY - seed.CenterY) <= 3.5).OrderBy(b => b.X).ToArray();
                remaining = remaining.Where(b => members.All(m => !ReferenceEquals(m, b))).ToList();
                lines.Add(new LayoutLine(pageGroup.Key, members.Average(m => m.CenterY), members));
            }
        }

        return lines;
    }

    private static string? ReadValueLeftOfLabel(IReadOnlyList<LayoutLine> lines, string label, string? skipWhenLabelIs = null)
    {
        foreach (var line in lines)
        {
            var skipped = skipWhenLabelIs is null
                ? Array.Empty<(int Start, int End)>()
                : FindLabelSpans(line, skipWhenLabelIs);
            foreach (var (start, end) in FindLabelSpans(line, label))
            {
                if (skipped.Any(skip => start >= skip.Start && end <= skip.End))
                {
                    continue;
                }

                var labelLeft = line.Blocks[start].X;
                PdfTextBlock? closest = null;
                for (var i = 0; i < start; i++)
                {
                    var block = line.Blocks[i];
                    if (block.Right - 0.5 > labelLeft)
                    {
                        continue;
                    }

                    var text = Normalize(block.Text);
                    if (!Number.IsMatch(text))
                    {
                        continue;
                    }

                    if (closest is null || block.Right > closest.Right)
                    {
                        closest = block;
                    }
                }

                if (closest is not null)
                {
                    return Normalize(closest.Text);
                }
            }
        }

        return null;
    }

    private static string? ValueUnder(LayoutLine header, LayoutLine values, string label)
    {
        if (!TryFindLabelSpan(header, label, out var start, out var end))
        {
            return null;
        }

        var left = header.Blocks[start].X - 18;
        var right = header.Blocks[end].Right + 18;
        var hits = values.Blocks
            .Where(b => b.CenterX >= left && b.CenterX <= right)
            .OrderBy(b => b.X)
            .Select(b => Normalize(b.Text))
            .Where(t => t.Length > 0)
            .ToArray();
        return hits.Length == 0 ? null : string.Join(" ", hits);
    }

    private static LayoutLine? NextLineBelow(IReadOnlyList<LayoutLine> lines, LayoutLine header)
    {
        return lines
            .Where(l => l.PageNumber == header.PageNumber && l.CenterY < header.CenterY - 4)
            .OrderByDescending(l => l.CenterY)
            .FirstOrDefault();
    }

    private static IReadOnlyList<LayoutLine> LinesUntil(IReadOnlyList<LayoutLine> lines, LayoutLine start, IReadOnlyList<string> stopLabels)
    {
        var started = false;
        var section = new List<LayoutLine>();
        foreach (var line in lines.Where(l => l.PageNumber == start.PageNumber).OrderByDescending(l => l.CenterY))
        {
            if (!started)
            {
                if (!ReferenceEquals(line, start) && Math.Abs(line.CenterY - start.CenterY) > 0.01)
                {
                    continue;
                }

                started = true;
            }

            if (section.Count > 0 && stopLabels.Any(s => ContainsLabel(line, s)))
            {
                break;
            }

            section.Add(line);
        }

        return section;
    }

    private static bool ContainsLabel(LayoutLine line, string label) => FindLabelSpans(line, label).Count > 0;

    private static bool TryFindLabelSpan(LayoutLine line, string label, out int start, out int end)
    {
        var spans = FindLabelSpans(line, label);
        if (spans.Count == 0)
        {
            start = -1;
            end = -1;
            return false;
        }

        start = spans[0].Start;
        end = spans[0].End;
        return true;
    }

    private static IReadOnlyList<(int Start, int End)> FindLabelSpans(LayoutLine line, string label)
    {
        var words = Normalize(label).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var texts = line.Blocks.Select(b => Normalize(b.Text)).ToArray();
        var reversed = words.Reverse().ToArray();
        var spans = new List<(int Start, int End)>();
        for (var i = 0; i <= texts.Length - words.Length; i++)
        {
            if (!TokensAdjacent(line, i, words.Length))
            {
                continue;
            }

            if (SequenceEquals(texts, i, words) || SequenceEquals(texts, i, reversed))
            {
                spans.Add((i, i + words.Length - 1));
            }
        }

        return spans;
    }

    private static bool SequenceEquals(string[] texts, int start, string[] words)
    {
        for (var k = 0; k < words.Length; k++)
        {
            if (!TokenEquals(texts[start + k], words[k]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TokensAdjacent(LayoutLine line, int start, int length)
    {
        for (var j = start + 1; j < start + length; j++)
        {
            if (line.Blocks[j].X - line.Blocks[j - 1].Right > 18)
            {
                return false;
            }
        }

        return true;
    }

    private static bool TokenEquals(string extracted, string logical)
    {
        var a = Normalize(extracted);
        var b = Normalize(logical);
        return a == b || ReverseText(a) == b;
    }

    private static bool DetectVisualHebrew(IReadOnlyList<PdfTextBlock> blocks)
    {
        string[] markers = ["גוש", "חלקה", "בעלויות", "בשלמות", "הבעלים", "דירה", "הערות"];
        return blocks.Any(b => markers.Contains(ReverseText(Normalize(b.Text))));
    }

    private static string ToLogicalHebrew(string text, bool visualHebrew)
    {
        var normalized = Normalize(text);
        if (!visualHebrew || !LooksLikeHebrewWord(normalized))
        {
            return normalized;
        }

        return ReverseText(normalized);
    }

    private static bool LooksLikeHebrewWord(string text) =>
        text.Any(IsHebrew) && text.All(ch => IsHebrew(ch) || char.IsPunctuation(ch) || ch is '"' or '\'' or ' ');

    private static bool IsHebrew(char ch) => ch is >= '\u0590' and <= '\u05FF';

    private static string ReverseText(string value)
    {
        var chars = value.ToCharArray();
        Array.Reverse(chars);
        return new string(chars);
    }

    private static bool IsMortgageHeading(LayoutLine line)
    {
        if (LineTokenCount(line) > 5 || IsMortgageTableHeader(line) || IsPageChrome(line))
        {
            return false;
        }

        return ContainsLabel(line, "משכנתאות")
            || ContainsLabel(line, "משכנתא")
            || ContainsLabel(line, "שעבודים")
            || ContainsLabel(line, "משכנתאות ושעבודים");
    }

    private static bool IsMortgageTableHeader(LayoutLine line)
    {
        var hasDeed = ContainsLabel(line, "מס' שטר") || ContainsLabel(line, "שטר");
        var hasDate = ContainsLabel(line, "תאריך");
        var hasNature = ContainsLabel(line, "מהות");
        var hasRank = ContainsLabel(line, "דרגה");
        var hasBeneficiary = ContainsLabel(line, "לטובת") || ContainsLabel(line, "המוטב");
        var markers = (hasDeed ? 1 : 0) + (hasDate ? 1 : 0) + (hasNature ? 1 : 0) + (hasRank ? 1 : 0) + (hasBeneficiary ? 1 : 0);
        return markers >= 2 && (hasDeed || hasDate);
    }

    private static bool IsEasementHeading(LayoutLine line) =>
        LineTokenCount(line) <= 5
        && !IsEasementTableHeader(line)
        && !IsPageChrome(line)
        && (ContainsLabel(line, "זיקות הנאה") || ContainsLabel(line, "זיקות"));

    private static bool IsRemarkHeading(LayoutLine line) =>
        LineTokenCount(line) <= 4
        && !IsRemarkTableHeader(line)
        && !IsPageChrome(line)
        && ContainsLabel(line, "הערות")
        && !ContainsLabel(line, "זיקות");

    private static bool IsEasementTableHeader(LayoutLine line)
    {
        var hasDeed = ContainsLabel(line, "מס' שטר") || ContainsLabel(line, "שטר");
        var hasDate = ContainsLabel(line, "תאריך");
        var hasEasement = ContainsLabel(line, "מהות הזיקה") || ContainsLabel(line, "תיאור הזיקה") || ContainsLabel(line, "הזיקה");
        return (hasDeed || hasDate) && hasEasement;
    }

    private static bool IsRemarkTableHeader(LayoutLine line)
    {
        var hasDeed = ContainsLabel(line, "מס' שטר") || ContainsLabel(line, "שטר");
        var hasDate = ContainsLabel(line, "תאריך");
        var hasBeneficiary = ContainsLabel(line, "המוטב") || ContainsLabel(line, "שם המוטב");
        return (hasDeed || hasDate) && hasBeneficiary && !ContainsLabel(line, "הבעלים");
    }

    private static bool TryReadEasementRow(
        LayoutLine header,
        LayoutLine line,
        out ParsedEasementRecord? record,
        out bool malformed,
        out bool continuation)
    {
        record = null;
        malformed = false;
        continuation = false;
        var deed = FirstNonEmpty(ValueUnder(header, line, "מס' שטר"), ValueUnder(header, line, "שטר"));
        var date = ValueUnder(header, line, "תאריך");
        var nature = ValueUnder(header, line, "מהות פעולה");
        var easementNature = ValueUnder(header, line, "מהות הזיקה");
        var description = ValueUnder(header, line, "תיאור הזיקה");
        var aligned = FirstNonEmpty(deed, date, nature, easementNature, description);
        if (aligned is null)
        {
            malformed = LineLooksLikeUnhandledRecord(line);
            return false;
        }

        var isNew = !string.IsNullOrWhiteSpace(deed) || !string.IsNullOrWhiteSpace(date);
        record = new ParsedEasementRecord(
            EmptyToNull(deed),
            EmptyToNull(date),
            CanonicalizePhrase(nature),
            CanonicalizePhrase(easementNature),
            CanonicalizePhrase(description),
            ReferencedLocationFrom(line));
        continuation = !isNew;
        return true;
    }

    private static bool TryReadRemarkRow(
        LayoutLine header,
        LayoutLine line,
        out ParsedRemarkRecord? record,
        out bool malformed,
        out bool continuation)
    {
        record = null;
        malformed = false;
        continuation = false;
        var deed = FirstNonEmpty(ValueUnder(header, line, "מס' שטר"), ValueUnder(header, line, "שטר"));
        var date = ValueUnder(header, line, "תאריך");
        var nature = ValueUnder(header, line, "מהות פעולה");
        var beneficiary = FirstNonEmpty(
            ValueUnder(header, line, "שם המוטב"),
            ValueUnder(header, line, "המוטב"));
        var aligned = FirstNonEmpty(deed, date, nature, beneficiary);
        if (aligned is null)
        {
            malformed = LineLooksLikeUnhandledRecord(line);
            return false;
        }

        var isNew = !string.IsNullOrWhiteSpace(deed) || !string.IsNullOrWhiteSpace(date);
        record = new ParsedRemarkRecord(
            EmptyToNull(deed),
            EmptyToNull(date),
            CanonicalizePhrase(nature),
            EmptyToNull(beneficiary),
            null);
        continuation = !isNew;
        return true;
    }

    private static bool LineLooksLikeUnhandledRecord(LayoutLine line)
    {
        var tokens = line.Blocks.Select(b => Normalize(b.Text)).Where(t => t.Length > 0).ToArray();
        return tokens.Any(t => DateToken.IsMatch(t) || DeedToken.IsMatch(t));
    }

    private static ParsedEasementRecord MergeEasementContinuation(
        ParsedEasementRecord current,
        ParsedEasementRecord extra,
        string lineText)
    {
        var location = current.ReferencedLocationText
            ?? extra.ReferencedLocationText
            ?? (ContainsNormalized(lineText, "על פני") || ContainsNormalized(lineText, "גוש/ספר") ? lineText : null);
        return current with
        {
            Nature = JoinParts(current.Nature, extra.Nature),
            EasementNature = JoinParts(current.EasementNature, extra.EasementNature),
            Description = JoinParts(current.Description, extra.Description ?? lineText),
            ReferencedLocationText = location,
            DeedReference = current.DeedReference ?? extra.DeedReference,
            RegistrationDateText = current.RegistrationDateText ?? extra.RegistrationDateText
        };
    }

    private static ParsedRemarkRecord MergeRemarkContinuation(
        ParsedRemarkRecord current,
        ParsedRemarkRecord extra,
        string lineText) =>
        current with
        {
            Nature = JoinParts(current.Nature, extra.Nature),
            Beneficiary = JoinParts(current.Beneficiary, extra.Beneficiary),
            Description = JoinParts(current.Description, extra.Description ?? lineText),
            DeedReference = current.DeedReference ?? extra.DeedReference,
            RegistrationDateText = current.RegistrationDateText ?? extra.RegistrationDateText
        };

    private static string? ReferencedLocationFrom(LayoutLine line)
    {
        var text = LineTextLogical(line);
        return ContainsNormalized(text, "על פני") || ContainsNormalized(text, "גוש/ספר") ? text : null;
    }

    private static string LineTextLogical(LayoutLine line)
    {
        var tokens = line.Blocks.Select(b => Normalize(b.Text)).Where(t => t.Length > 0).ToArray();
        if (tokens.Count(t => t.Any(IsHebrew)) >= Math.Max(1, tokens.Length / 2))
        {
            Array.Reverse(tokens);
        }

        return string.Join(" ", tokens);
    }

    private static bool TryReadMortgageRow(
        LayoutLine header,
        LayoutLine line,
        out ParsedMortgageRecord? record,
        out bool malformed,
        out bool continuation)
    {
        record = null;
        malformed = false;
        continuation = false;
        var deed = FirstNonEmpty(
            ValueUnder(header, line, "מס' שטר"),
            ValueUnder(header, line, "שטר"));
        var date = ValueUnder(header, line, "תאריך");
        var nature = FirstNonEmpty(
            ValueUnder(header, line, "מהות פעולה"),
            ValueUnder(header, line, "מהות"));
        var rankText = ValueUnder(header, line, "דרגה");
        var beneficiary = FirstNonEmpty(
            ValueUnder(header, line, "לטובת"),
            ValueUnder(header, line, "שם המוטב"),
            ValueUnder(header, line, "המוטב"));
        var amount = ValueUnder(header, line, "סכום");
        var currency = ValueUnder(header, line, "מטבע");
        int? rank = null;
        if (!string.IsNullOrWhiteSpace(rankText) && int.TryParse(rankText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedRank))
        {
            rank = parsedRank;
        }

        var aligned = FirstNonEmpty(deed, date, nature, rankText, beneficiary, amount, currency);
        if (aligned is null)
        {
            var tokens = line.Blocks.Select(b => Normalize(b.Text)).Where(t => t.Length > 0).ToArray();
            if (tokens.Any(t => DateToken.IsMatch(t) || DeedToken.IsMatch(t)))
            {
                malformed = true;
            }

            return false;
        }

        var isNew = !string.IsNullOrWhiteSpace(deed) || !string.IsNullOrWhiteSpace(date) || rank is not null;
        record = new ParsedMortgageRecord(rank, EmptyToNull(beneficiary), EmptyToNull(date), EmptyToNull(deed), EmptyToNull(amount), EmptyToNull(currency), EmptyToNull(nature));
        if (!isNew)
        {
            continuation = true;
        }

        return true;
    }

    private static ParsedMortgageRecord MergeContinuation(ParsedMortgageRecord current, ParsedMortgageRecord extra) =>
        current with
        {
            Beneficiary = JoinParts(current.Beneficiary, extra.Beneficiary),
            AmountText = JoinParts(current.AmountText, extra.AmountText),
            Currency = current.Currency ?? extra.Currency,
            Nature = JoinParts(current.Nature, extra.Nature),
            DeedReference = current.DeedReference ?? extra.DeedReference,
            RegistrationDateText = current.RegistrationDateText ?? extra.RegistrationDateText,
            Rank = current.Rank ?? extra.Rank
        };

    private static string? JoinParts(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left))
        {
            return EmptyToNull(right);
        }

        if (string.IsNullOrWhiteSpace(right))
        {
            return left;
        }

        return $"{left} {right}";
    }

    private static IReadOnlyList<LayoutLine> SectionBody(
        IReadOnlyList<LayoutLine> lines,
        LayoutLine start,
        IReadOnlyList<string> stopLabels)
    {
        var ordered = lines.OrderBy(l => l.PageNumber).ThenByDescending(l => l.CenterY).ToList();
        var startIndex = ordered.FindIndex(l =>
            ReferenceEquals(l, start) || (l.PageNumber == start.PageNumber && Math.Abs(l.CenterY - start.CenterY) < 0.05));
        if (startIndex < 0)
        {
            return [];
        }

        var body = new List<LayoutLine>();
        for (var i = startIndex; i < ordered.Count; i++)
        {
            var line = ordered[i];
            if (body.Count > 0 && !IsPageChrome(line) && IsSectionStop(line, stopLabels))
            {
                break;
            }

            body.Add(line);
        }

        return body;
    }

    private static bool IsSectionStop(LayoutLine line, IReadOnlyList<string> stopLabels) =>
        LineTokenCount(line) <= 6 && stopLabels.Any(s => ContainsLabel(line, s));

    private static bool IsPageChrome(LayoutLine line)
    {
        if (ContainsLabel(line, "עמוד")
            || ContainsLabel(line, "שעה")
            || ContainsNormalized(Join(line), "לשכת רישום מקרקעין")
            || ContainsNormalized(Join(line), "העתק רישום")
            || ContainsNormalized(Join(line), "אגרה שולמה")
            || ContainsNormalized(Join(line), "חתימה אלקטרונית")
            || ContainsNormalized(Join(line), "מס' נסח")
            || ContainsNormalized(Join(line), "מס נסח"))
        {
            return true;
        }

        if (ContainsLabel(line, "תאריך") && LineTokenCount(line) <= 3 && !ContainsLabel(line, "שטר"))
        {
            return true;
        }

        return ContainsLabel(line, "גוש") && ContainsLabel(line, "חלקה") && ContainsLabel(line, "תת חלקה");
    }

    private static int LineTokenCount(LayoutLine line) =>
        line.Blocks.Select(b => Normalize(b.Text)).Count(t => t.Length > 0);

    private static string Join(LayoutLine line) =>
        string.Join(" ", line.Blocks.Select(b => Normalize(b.Text)));

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static string? CanonicalizePhrase(string? text)
    {
        var value = EmptyToNull(text);
        if (value is null)
        {
            return null;
        }

        var tokens = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length <= 1)
        {
            return value;
        }

        if (tokens.All(t => t.Any(IsHebrew) || t.Any(ch => char.IsPunctuation(ch) || ch is '/' or '-')))
        {
            Array.Reverse(tokens);
            return string.Join(" ", tokens);
        }

        return value;
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static ParsedSection<object> SectionFromHeading(string haystack, IReadOnlyList<string> headings, string name)
    {
        if (headings.Any(h => ContainsNormalized(haystack, h)))
        {
            return ParsedSection<object>.Unsupported($"The {name} section is present but is not semantically mapped in this slice.");
        }

        return ParsedSection<object>.NotParsed($"The {name} section heading was not found.");
    }

    private static bool ContainsNormalized(string haystack, string label)
    {
        var hayWords = Normalize(haystack).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var labelWords = Normalize(label).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (labelWords.All(w => hayWords.Any(h => TokenEquals(h, w))))
        {
            return true;
        }

        var compactHay = string.Concat(hayWords);
        var compactLabel = string.Concat(labelWords);
        return compactHay.Contains(compactLabel, StringComparison.Ordinal)
            || compactHay.Contains(ReverseText(compactLabel), StringComparison.Ordinal);
    }

    private static string? ReadRegistryOffice(IReadOnlyList<LayoutLine> lines)
    {
        foreach (var line in lines)
        {
            var text = string.Join(" ", line.Blocks.Select(b => Normalize(b.Text)));
            if (ContainsNormalized(text, "לשכת רישום מקרקעין"))
            {
                return "לשכת רישום מקרקעין";
            }
        }

        return null;
    }

    private static string? ReadExtractType(string text)
    {
        if (ContainsNormalized(text, "בית משותף") || ContainsNormalized(text, "פנקס הבתים המשותפים"))
        {
            return "CondominiumRegisterExtract";
        }

        return null;
    }

    private static string? ValueUnderUnitShare(IReadOnlyList<LayoutLine> lines)
    {
        var header = lines.FirstOrDefault(l => ContainsLabel(l, "החלק ברכוש המשותף"));
        var values = header is null ? null : NextLineBelow(lines, header);
        return header is null || values is null ? null : ValueUnder(header, values, "החלק ברכוש המשותף");
    }

    private static bool IsOwnerLabel(string text) =>
        text is "הבעלים" or "ת.ז" or "ת.ז." or "ת\"ז" or "מספר" or "זהות" or "החלק" or "בנכס" or "בעלויות";

    private static OwnershipShare? ParseShare(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || !Fraction.IsMatch(text))
        {
            return null;
        }

        var parts = text.Split('/');
        return OwnershipShare.Create(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    private static decimal? ParseDecimal(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string Normalize(string text)
    {
        var value = text.Trim()
            .Replace('\u05F4', '"')
            .Replace('״', '"')
            .Replace('“', '"')
            .Replace('”', '"')
            .Trim(':', '：', '.', ',', ';', '·');
        return ExtraWhitespace.Replace(value, " ");
    }
}

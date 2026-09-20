using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using PropertyIntelligence.Infrastructure.Rendering;

namespace PropertyIntelligence.Infrastructure.Fixtures;

public enum SyntheticRightLayout
{
    DefaultHeadingOnly,
    Omitted,
    HeadingOnly,
    SingleRecord,
    MultipleRecords,
    Continuation,
    Malformed
}

public sealed record SyntheticEasementRow(
    string DeedReference,
    string RegistrationDate,
    string Nature,
    string EasementNature,
    string Description)
{
    public static SyntheticEasementRow First() =>
        new("21/111", "05/06/2018", "זיקת הנאה", "חלקה", "לפי שטר");

    public static SyntheticEasementRow Second() =>
        First() with { DeedReference = "21/112", RegistrationDate = "07/08/2019", Description = "מוצג בדיקה" };
}

public sealed record SyntheticRemarkRow(
    string DeedReference,
    string RegistrationDate,
    string Nature,
    string Beneficiary)
{
    public static SyntheticRemarkRow First() =>
        new("31/221", "09/10/2015", "הערה בדבר בדיקה", "RashutA");

    public static SyntheticRemarkRow Second() =>
        First() with { DeedReference = "31/222", RegistrationDate = "11/12/2016", Beneficiary = "RashutB", Nature = "הערה אחרת" };
}

public enum SyntheticMortgageLayout
{
    Omitted,
    EmptyTable,
    SingleRecord,
    MultipleRecords,
    HeadingOnly,
    CrossPage
}

public sealed record SyntheticMortgageRow(
    string DeedReference,
    string RegistrationDate,
    string Nature,
    string Rank,
    string Beneficiary,
    string? Amount = null,
    string? Currency = null)
{
    public static SyntheticMortgageRow First() =>
        new("12/345", "01/02/2020", "משכנתא", "1", "BankA", "100000", "NIS");

    public static SyntheticMortgageRow Second() =>
        First() with
        {
            DeedReference = "12/346",
            RegistrationDate = "03/04/2021",
            Rank = "2",
            Beneficiary = "BankB",
            Amount = "50000"
        };
}

public sealed record SyntheticTabuPdfSpec(
    string Gush,
    string Parcel,
    string SubParcel,
    string UnitArea,
    string FloorDescription,
    string UnitDescription,
    string CommonPropertyShare,
    string OwnerDisplayName,
    string? ApartmentNumberDecoy = null,
    bool IncludeEasementsHeading = true,
    bool IncludeRemarksHeading = true,
    bool IncludeMortgageHeading = false,
    SyntheticMortgageLayout MortgageLayout = SyntheticMortgageLayout.Omitted,
    SyntheticRightLayout EasementLayout = SyntheticRightLayout.DefaultHeadingOnly,
    SyntheticRightLayout RemarkLayout = SyntheticRightLayout.DefaultHeadingOnly,
    string RegistryOffice = "לשכת רישום מקרקעין בדיקה")
{
    public static SyntheticTabuPdfSpec MatchingFixtureParcel(string subParcel = "8") => new(
        "6962",
        "123",
        subParcel,
        "91",
        "שניה",
        "דירה",
        "3/100",
        "Synthetic Owner A");

    public static SyntheticTabuPdfSpec MatchingGoldenParcel(string subParcel = "8") => MatchingFixtureParcel(subParcel) with
    {
        Gush = "38103",
        Parcel = "20",
        OwnerDisplayName = "Private Owner Secret"
    };

    public static SyntheticTabuPdfSpec GushMismatch() => MatchingFixtureParcel() with { Gush = "38104" };

    public static SyntheticTabuPdfSpec ParcelMismatch() => MatchingFixtureParcel() with { Parcel = "999" };

    public static SyntheticTabuPdfSpec ApartmentNotSubParcel() => MatchingFixtureParcel("17") with { ApartmentNumberDecoy = "8" };

    public static SyntheticTabuPdfSpec WithMortgages(SyntheticMortgageLayout layout) =>
        MatchingFixtureParcel() with { MortgageLayout = layout };

    public static SyntheticTabuPdfSpec WithEasements(SyntheticRightLayout layout) =>
        MatchingFixtureParcel() with { EasementLayout = layout, IncludeEasementsHeading = layout != SyntheticRightLayout.Omitted };

    public static SyntheticTabuPdfSpec WithRemarks(SyntheticRightLayout layout) =>
        MatchingFixtureParcel() with { RemarkLayout = layout, IncludeRemarksHeading = layout != SyntheticRightLayout.Omitted };

    public static SyntheticTabuPdfSpec WithRights(SyntheticRightLayout easements, SyntheticRightLayout remarks) =>
        MatchingFixtureParcel() with
        {
            EasementLayout = easements,
            RemarkLayout = remarks,
            IncludeEasementsHeading = easements != SyntheticRightLayout.Omitted,
            IncludeRemarksHeading = remarks != SyntheticRightLayout.Omitted
        };
}

public static class SyntheticTabuPdfFactory
{
    static SyntheticTabuPdfFactory()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        RegisterFont("NotoSansHebrew-Regular.ttf");
        RegisterFont("NotoSans-Regular.ttf");
    }

    public static byte[] Create(SyntheticTabuPdfSpec spec)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(text => text
                    .FontFamily(QuestPdfReportRenderer.FamilyHebrew, QuestPdfReportRenderer.FamilyLatin)
                    .FontSize(11)
                    .FontColor(Colors.Black));
                page.Content().Column(column =>
                {
                    column.Spacing(10);
                    column.Item().Text("SYNTHETIC TEST DOCUMENT — NOT AN OFFICIAL EXTRACT").Bold().FontFamily(QuestPdfReportRenderer.FamilyLatin);
                    column.Item().Text(spec.RegistryOffice);
                    column.Item().Text("בית משותף");
                    column.Item().Row(row =>
                    {
                        row.ConstantItem(28).Text(spec.SubParcel);
                        row.ConstantItem(78).Text("תת חלקה");
                        row.ConstantItem(36).Text(spec.Parcel);
                        row.ConstantItem(48).Text("חלקה");
                        row.ConstantItem(52).Text(spec.Gush);
                        row.ConstantItem(36).Text("גוש");
                    });
                    if (!string.IsNullOrWhiteSpace(spec.ApartmentNumberDecoy))
                    {
                        column.Item().Text($"מספר דירה {spec.ApartmentNumberDecoy}");
                    }

                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Text("החלק ברכוש המשותף");
                        row.RelativeItem().Text("שטח במ\"ר");
                        row.RelativeItem().Text("תיאור קומה");
                        row.RelativeItem().Text("תיאור דירה");
                    });
                    column.Item().Row(row =>
                    {
                        row.RelativeItem().Text(spec.CommonPropertyShare);
                        row.RelativeItem().Text(spec.UnitArea);
                        row.RelativeItem().Text(spec.FloorDescription);
                        row.RelativeItem().Text(spec.UnitDescription);
                    });
                    column.Item().Text("שטח במ\"ר");
                    column.Item().Text("927");
                    column.Item().Text("בעלויות");
                    column.Item().Text("הבעלים");
                    column.Item().Text(spec.OwnerDisplayName);
                    column.Item().Text("החלק בנכס");
                    column.Item().Text("בשלמות");
                    RenderMortgages(column, spec);
                    RenderEasements(column, spec);
                    RenderRemarks(column, spec);
                });
            });
        }).GeneratePdf();
    }

    private static void RenderMortgages(ColumnDescriptor column, SyntheticTabuPdfSpec spec)
    {
        var layout = spec.MortgageLayout;
        if (layout == SyntheticMortgageLayout.Omitted && spec.IncludeMortgageHeading)
        {
            layout = SyntheticMortgageLayout.HeadingOnly;
        }

        if (layout == SyntheticMortgageLayout.Omitted)
        {
            return;
        }

        column.Item().Text("משכנתאות");
        if (layout == SyntheticMortgageLayout.HeadingOnly)
        {
            return;
        }

        MortgageHeaderRow(column);
        if (layout == SyntheticMortgageLayout.EmptyTable)
        {
            column.Item().Text("סוף נתונים");
            return;
        }

        if (layout == SyntheticMortgageLayout.CrossPage)
        {
            column.Item().PageBreak();
        }

        IReadOnlyList<SyntheticMortgageRow> rows = layout switch
        {
            SyntheticMortgageLayout.MultipleRecords => [SyntheticMortgageRow.First(), SyntheticMortgageRow.Second()],
            _ => [SyntheticMortgageRow.First()]
        };
        foreach (var row in rows)
        {
            MortgageValueRow(column, row);
        }

        column.Item().Text("סוף נתונים");
    }

    private static void MortgageHeaderRow(ColumnDescriptor column)
    {
        column.Item().Row(row =>
        {
            row.RelativeItem().Text("מטבע");
            row.RelativeItem().Text("סכום");
            row.RelativeItem().Text("לטובת");
            row.RelativeItem().Text("דרגה");
            row.RelativeItem().Text("מהות פעולה");
            row.RelativeItem().Text("תאריך");
            row.RelativeItem().Text("מס' שטר");
        });
    }

    private static void MortgageValueRow(ColumnDescriptor column, SyntheticMortgageRow mortgage)
    {
        column.Item().Row(row =>
        {
            row.RelativeItem().Text(mortgage.Currency ?? "");
            row.RelativeItem().Text(mortgage.Amount ?? "");
            row.RelativeItem().Text(mortgage.Beneficiary);
            row.RelativeItem().Text(mortgage.Rank);
            row.RelativeItem().Text(mortgage.Nature);
            row.RelativeItem().Text(mortgage.RegistrationDate);
            row.RelativeItem().Text(mortgage.DeedReference);
        });
    }

    private static void RenderEasements(ColumnDescriptor column, SyntheticTabuPdfSpec spec)
    {
        var layout = EffectiveRightLayout(spec.EasementLayout, spec.IncludeEasementsHeading);
        if (layout == SyntheticRightLayout.Omitted)
        {
            return;
        }

        column.Item().Text("זיקות הנאה");
        if (layout is SyntheticRightLayout.DefaultHeadingOnly or SyntheticRightLayout.HeadingOnly)
        {
            return;
        }

        column.Item().Row(row =>
        {
            row.RelativeItem().Text("תיאור הזיקה");
            row.RelativeItem().Text("מהות הזיקה");
            row.RelativeItem().Text("מהות פעולה");
            row.RelativeItem().Text("תאריך");
            row.RelativeItem().Text("מס' שטר");
        });
        if (layout == SyntheticRightLayout.Malformed)
        {
            column.Item().Text("01/01/2020 99/99");
            return;
        }

        IReadOnlyList<SyntheticEasementRow> rows = layout == SyntheticRightLayout.MultipleRecords
            ? [SyntheticEasementRow.First(), SyntheticEasementRow.Second()]
            : [SyntheticEasementRow.First()];
        foreach (var item in rows)
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Text(item.Description);
                row.RelativeItem().Text(item.EasementNature);
                row.RelativeItem().Text(item.Nature);
                row.RelativeItem().Text(item.RegistrationDate);
                row.RelativeItem().Text(item.DeedReference);
            });
        }

        if (layout == SyntheticRightLayout.Continuation)
        {
            column.Item().Text("על פני גוש/ספר חלקה/דף בדיקה");
        }
    }

    private static void RenderRemarks(ColumnDescriptor column, SyntheticTabuPdfSpec spec)
    {
        var layout = EffectiveRightLayout(spec.RemarkLayout, spec.IncludeRemarksHeading);
        if (layout == SyntheticRightLayout.Omitted)
        {
            return;
        }

        column.Item().Text("הערות");
        if (layout is SyntheticRightLayout.DefaultHeadingOnly or SyntheticRightLayout.HeadingOnly)
        {
            return;
        }

        column.Item().Row(row =>
        {
            row.RelativeItem().Text("שם המוטב");
            row.RelativeItem().Text("מהות פעולה");
            row.RelativeItem().Text("תאריך");
            row.RelativeItem().Text("מס' שטר");
        });
        if (layout == SyntheticRightLayout.Malformed)
        {
            column.Item().Text("02/02/2020 88/88");
            return;
        }

        IReadOnlyList<SyntheticRemarkRow> rows = layout == SyntheticRightLayout.MultipleRecords
            ? [SyntheticRemarkRow.First(), SyntheticRemarkRow.Second()]
            : [SyntheticRemarkRow.First()];
        foreach (var item in rows)
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Text(item.Beneficiary);
                row.RelativeItem().Text(item.Nature);
                row.RelativeItem().Text(item.RegistrationDate);
                row.RelativeItem().Text(item.DeedReference);
            });
        }

        if (layout == SyntheticRightLayout.Continuation)
        {
            column.Item().Text("סעיף בדיקה סינתטי להערה");
        }
    }

    private static SyntheticRightLayout EffectiveRightLayout(SyntheticRightLayout layout, bool includeHeading) =>
        layout == SyntheticRightLayout.Omitted && includeHeading
            ? SyntheticRightLayout.DefaultHeadingOnly
            : layout;

    private static void RegisterFont(string fileName)
    {
        var resource = $"PropertyIntelligence.Infrastructure.Fonts.{fileName}";
        using var stream = typeof(QuestPdfReportRenderer).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded font {fileName} was not found.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        copy.Position = 0;
        FontManager.RegisterFontFromStream(copy);
    }
}

using PropertyIntelligence.Application.Abstractions;
using PropertyIntelligence.Application.Reports;
using PropertyIntelligence.Domain.Reports;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PropertyIntelligence.Infrastructure.Rendering;

public sealed class QuestPdfReportRenderer : IReportPdfRenderer
{
    public const string FamilyHebrew = "Noto Sans Hebrew";
    public const string FamilyLatin = "Noto Sans";

    static QuestPdfReportRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
        RegisterFont("NotoSansHebrew-Regular.ttf", FamilyHebrew);
        RegisterFont("NotoSans-Regular.ttf", FamilyLatin);
    }

    public Task<ReportPdfRenderResult> RenderAsync(ReportPdfRenderRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var model = ReportPdfDocumentBuilder.Build(
            request.SnapshotJson,
            request.BrandingRevision,
            request.SystemCover,
            request.LogoBytes,
            request.LogoContentType,
            request.Locale);
        var bytes = Document.Create(container => Compose(container, model)).GeneratePdf();
        return Task.FromResult(new ReportPdfRenderResult(
            bytes,
            "application/pdf",
            ReportPdf.QuestRendererId,
            ReportPdf.QuestRendererVersion));
    }

    private static void Compose(IDocumentContainer container, ReportPdfDocument model)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(36);
            page.MarginVertical(32);
            page.PageColor(Colors.White);
            page.ContentFromRightToLeft();
            page.DefaultTextStyle(text => text
                .FontFamily(FamilyHebrew, FamilyLatin)
                .FontSize(10)
                .FontColor(Colors.Grey.Darken3));

            page.Header().Element(h => Header(h, model));
            page.Content().Element(c => Body(c, model));
            page.Footer().Element(f => Footer(f, model));
        });
    }

    private static void Header(IContainer container, ReportPdfDocument model)
    {
        if (model.Cover.CustomerFacing)
        {
            container.Column(column =>
            {
                column.Item().ShowOnce().Element(c => CustomerCover(c, model));
                column.Item().SkipOnce().Element(c => CustomerRunningHeader(c, model));
            });
            return;
        }

        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text(model.Cover.Title).FontSize(18).Bold().FontFamily(FamilyHebrew, FamilyLatin);
                    left.Item().PaddingTop(4).Text(model.Cover.PreparedBy).FontSize(12).Bold();
                    if (!string.IsNullOrWhiteSpace(model.Cover.Address))
                    {
                        left.Item().Text(model.Cover.Address!);
                    }

                    var contact = string.Join(" · ", new[] { model.Cover.Phone, model.Cover.Email, model.Cover.Website }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    if (contact.Length > 0)
                    {
                        left.Item().Text(contact);
                    }

                    if (!string.IsNullOrWhiteSpace(model.Cover.ProfessionalRegistrationText))
                    {
                        left.Item().Text(model.Cover.ProfessionalRegistrationText!);
                    }
                });

                if (model.Cover.LogoBytes is { Length: > 0 })
                {
                    row.ConstantItem(72).Height(72).AlignRight().Image(model.Cover.LogoBytes).FitArea();
                }
            });

            column.Item().PaddingTop(8).BorderBottom(1).BorderColor(Colors.Grey.Lighten1);
            column.Item().PaddingTop(6).Text(text =>
            {
                text.Span($"Report {model.Cover.ReportId:D} · Case {model.Cover.PropertyCaseId:D}").FontSize(8).FontFamily(FamilyLatin, FamilyHebrew);
                text.Span($" · {model.Cover.GeneratedAt:u} · schema {model.Cover.SchemaVersion}").FontSize(8).FontFamily(FamilyLatin, FamilyHebrew);
            });
        });
    }

    private static void Body(IContainer container, ReportPdfDocument model)
    {
        container.PaddingTop(8).Column(column =>
        {
            column.Spacing(10);
            if (!model.Cover.CustomerFacing)
            {
                column.Item().Element(c => Executive(c, model));
            }

            foreach (var section in model.Sections)
            {
                column.Item().Element(c => Section(c, section));
            }

            column.Item().Element(c => Disclaimer(c, model));
        });
    }

    private static void Executive(IContainer container, ReportPdfDocument model)
    {
        container.Column(column =>
        {
            column.Item().Text(Heading("סטטוס מנהלים / Executive status")).FontSize(13).Bold();
            column.Item().PaddingTop(4).Text(ReportPdfDocumentBuilder.ExecutiveIntro(model.Cover.Locale)).Italic();
            column.Item().PaddingTop(6).Text($"{model.Executive.ReviewRequiredCount} items require professional review.");
            if (model.Executive.ReviewCodes.Count > 0)
            {
                column.Item().Text(string.Join(", ", model.Executive.ReviewCodes)).FontFamily(FamilyLatin, FamilyHebrew);
            }

            column.Item().PaddingTop(4).Text("Sections present: " + string.Join(", ", model.Executive.PresentSectionIds))
                .FontFamily(FamilyLatin, FamilyHebrew);
            foreach (var coverage in model.Executive.Coverage)
            {
                column.Item().Text($"{coverage.Source}: {coverage.State}").FontFamily(FamilyLatin, FamilyHebrew);
            }

            if (model.Executive.ClaimCount > 0)
            {
                var counts = string.Join(", ", model.Executive.ClaimStatusCounts.Select(kv => $"{kv.Key}={kv.Value}"));
                column.Item().Text($"Claim assessments: {model.Executive.ClaimCount} ({counts})")
                    .FontFamily(FamilyLatin, FamilyHebrew);
            }
        });
    }

    private static void Section(IContainer container, ReportPdfRenderedSection section)
    {
        var keepTogether = section.Blocks.Count <= 2;
        container.Element(root =>
        {
            if (keepTogether)
            {
                root.ShowEntire().Element(inner => SectionBody(inner, section));
                return;
            }

            SectionBody(root, section);
        });
    }

    private static void SectionBody(IContainer container, ReportPdfRenderedSection section)
    {
        container.Column(column =>
        {
            column.Item().Text(section.Heading).FontSize(14).Bold();
            var blocks = section.Blocks;
            for (var i = 0; i < blocks.Count;)
            {
                if (blocks[i].Kind == "subheading")
                {
                    var end = i + 1;
                    while (end < blocks.Count && blocks[end].Kind != "subheading")
                    {
                        end++;
                    }

                    var group = blocks.Skip(i).Take(end - i).ToArray();
                    i = end;
                    column.Item().ShowEntire().Column(inner =>
                    {
                        foreach (var block in group)
                        {
                            inner.Item().PaddingTop(3).Element(c => Block(c, block));
                        }
                    });
                    continue;
                }

                var current = blocks[i++];
                column.Item().PaddingTop(3).Element(c =>
                {
                    if (current.Kind is "card" or "table" or "fields")
                    {
                        c.ShowEntire().Element(inner => Block(inner, current));
                        return;
                    }

                    Block(c, current);
                });
            }
        });
    }

    private static void Block(IContainer container, ReportPdfBlock block)
    {
        if (block.Kind == "subheading")
        {
            container.PaddingTop(8).Text(block.Text).FontSize(11).SemiBold().FontFamily(FamilyHebrew, FamilyLatin);
            return;
        }

        if (block.Kind == "table" && block.Table is { Count: > 0 })
        {
            container.Column(column =>
            {
                if (!string.IsNullOrWhiteSpace(block.Title))
                {
                    column.Item().PaddingBottom(4).Text(block.Title).SemiBold();
                }

                column.Item().Table(table =>
                {
                    var columns = block.Table[0].Count;
                    table.ColumnsDefinition(def =>
                    {
                        if (columns == 2)
                        {
                            def.RelativeColumn(2);
                            def.RelativeColumn(3);
                        }
                        else
                        {
                            for (var i = 0; i < columns; i++)
                            {
                                def.RelativeColumn();
                            }
                        }
                    });

                    for (var r = 0; r < block.Table.Count; r++)
                    {
                        var row = block.Table[r];
                        foreach (var cell in row)
                        {
                            table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).PaddingHorizontal(6).Text(text =>
                            {
                                var span = text.Span(cell).FontSize(9).FontFamily(FamilyHebrew, FamilyLatin);
                                if (r == 0)
                                {
                                    span.SemiBold();
                                }
                            });
                        }
                    }
                });
            });
            return;
        }

        if (block.Kind == "fields" && block.Table is { Count: > 0 })
        {
            container.Border(0.6f).BorderColor(Colors.Grey.Lighten1).Padding(8).Column(column =>
            {
                if (!string.IsNullOrWhiteSpace(block.Title))
                {
                    column.Item().PaddingBottom(6).Text(block.Title).SemiBold().FontFamily(FamilyHebrew, FamilyLatin);
                }

                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(def =>
                    {
                        def.RelativeColumn(2);
                        def.RelativeColumn(5);
                    });

                    foreach (var row in block.Table)
                    {
                        var label = row.Count > 0 ? row[0] : "";
                        var value = row.Count > 1 ? row[1] : "";
                        table.Cell().PaddingVertical(2).Text(label).FontSize(9).SemiBold().FontFamily(FamilyHebrew, FamilyLatin);
                        table.Cell().PaddingVertical(2).Text(value).FontSize(9).FontFamily(FamilyHebrew, FamilyLatin);
                    }
                });
            });
            return;
        }

        if (block.Kind == "card")
        {
            container.Border(0.6f).BorderColor(Colors.Grey.Lighten1).Padding(8).Column(column =>
            {
                if (!string.IsNullOrWhiteSpace(block.Title))
                {
                    column.Item().Text(block.Title).SemiBold().FontFamily(FamilyHebrew, FamilyLatin);
                }

                if (!string.IsNullOrWhiteSpace(block.Text))
                {
                    column.Item().PaddingTop(3).Text(block.Text).FontFamily(FamilyHebrew, FamilyLatin);
                }
            });
            return;
        }

        container.Column(column =>
        {
            if (!string.IsNullOrWhiteSpace(block.Title))
            {
                var title = column.Item().Text(block.Title).SemiBold().FontFamily(FamilyHebrew, FamilyLatin);
                if (block.Kind == "compact")
                {
                    title.FontSize(9).FontColor(Colors.Grey.Darken2);
                }
            }

            if (block.Kind is "note" or "limitation" or "wording")
            {
                column.Item().Background(Colors.Grey.Lighten4).Padding(6).Text(block.Text).FontSize(9);
            }
            else if (block.Kind == "compact")
            {
                column.Item().Text(block.Text).FontSize(8).FontColor(Colors.Grey.Darken2).FontFamily(FamilyHebrew, FamilyLatin);
            }
            else
            {
                column.Item().Text(block.Text);
            }
        });
    }

    private static void Disclaimer(IContainer container, ReportPdfDocument model)
    {
        var disclaimer = model.Disclaimer;
        container.Border(1).BorderColor(Colors.Grey.Darken1).Padding(8).Column(column =>
        {
            column.Item().Text(model.Cover.CustomerFacing ? CustomerReportCopy.DisclaimerHeading : "Disclaimer / הבהרה").FontSize(13).Bold();
            if (!model.Cover.CustomerFacing)
            {
                column.Item().PaddingTop(4).Text(disclaimer.Code).FontFamily(FamilyLatin, FamilyHebrew).SemiBold();
            }

            column.Item().PaddingTop(4).Text(disclaimer.Text);
            if (!model.Cover.CustomerFacing)
            {
                column.Item().PaddingTop(4).Text("This is not a legal opinion, appraisal, or purchase recommendation.")
                    .FontFamily(FamilyLatin, FamilyHebrew);
            }
        });
    }

    private static void Footer(IContainer container, ReportPdfDocument model)
    {
        var footerText = model.Cover.FooterText
            ?? (string.Equals(model.Cover.PreparedBy, CustomerReportCopy.Title, StringComparison.Ordinal)
                ? CustomerReportCopy.NeutralIdentity
                : model.Cover.PreparedBy);
        container.Column(column =>
        {
            column.Item().BorderTop(1).BorderColor(Colors.Grey.Lighten1).PaddingTop(6).Row(row =>
            {
                row.RelativeItem().AlignRight().Text(footerText).FontSize(8);
                row.ConstantItem(88).AlignLeft().ContentFromLeftToRight().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontFamily(FamilyLatin, FamilyHebrew));
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        });
    }

    private static void CustomerCover(IContainer container, ReportPdfDocument model)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text(model.Cover.Title).FontSize(20).Bold().FontFamily(FamilyHebrew, FamilyLatin);
                    left.Item().PaddingTop(8).Element(c => CustomerAddress(c, model, 13));

                    if (!string.IsNullOrWhiteSpace(model.Cover.CadastralLine))
                    {
                        foreach (var line in model.Cover.CadastralLine!.Split('\n'))
                        {
                            left.Item().PaddingTop(2).Text(line).FontSize(9).FontColor(Colors.Grey.Darken2);
                        }
                    }

                    left.Item().PaddingTop(8).Element(c => CustomerDate(c, model));
                    if (!string.IsNullOrWhiteSpace(model.Cover.PreparedBy)
                        && !string.Equals(model.Cover.PreparedBy, model.Cover.Title, StringComparison.Ordinal)
                        && !string.Equals(model.Cover.PreparedBy, CustomerReportCopy.NeutralIdentity, StringComparison.Ordinal))
                    {
                        left.Item().PaddingTop(4).Text(model.Cover.PreparedBy).FontSize(10);
                    }

                    if (!string.IsNullOrWhiteSpace(model.Cover.ProfessionalRegistrationText))
                    {
                        left.Item().Text(model.Cover.ProfessionalRegistrationText!).FontSize(8);
                    }
                });

                if (model.Cover.LogoBytes is { Length: > 0 })
                {
                    row.ConstantItem(72).Height(72).AlignRight().Image(model.Cover.LogoBytes).FitArea();
                }
            });
            column.Item().PaddingTop(8).BorderBottom(1).BorderColor(Colors.Grey.Lighten1);
        });
    }

    private static void CustomerRunningHeader(IContainer container, ReportPdfDocument model)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Text(model.Cover.Title).FontSize(9).SemiBold();
                row.RelativeItem().AlignLeft().Element(c => CustomerAddress(c, model, 8, Colors.Grey.Darken2));
            });
            column.Item().PaddingTop(4).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1);
        });
    }

    private static void CustomerAddress(IContainer container, ReportPdfDocument model, float size, string? color = null)
    {
        var street = model.Cover.AddressStreet ?? "";
        var number = model.Cover.AddressHouseNumber ?? "";
        var city = model.Cover.AddressCity ?? "";
        if (street.Length == 0 && number.Length == 0 && city.Length == 0)
        {
            if (string.IsNullOrWhiteSpace(model.Cover.PropertyAddressLine))
            {
                container.Text("");
                return;
            }

            ApplyColor(container.Text(model.Cover.PropertyAddressLine!).FontSize(size), color);
            return;
        }

        container.Row(row =>
        {
            if (street.Length > 0)
            {
                row.AutoItem().Element(c => ApplyColor(c.Text(street).FontSize(size), color));
            }

            if (number.Length > 0)
            {
                var numberText = city.Length > 0 ? $"{number}," : number;
                row.AutoItem().PaddingHorizontal(3).ContentFromLeftToRight()
                    .Element(c => ApplyColor(c.Text(numberText).FontSize(size).FontFamily(FamilyLatin, FamilyHebrew), color));
            }

            if (city.Length > 0)
            {
                row.AutoItem().Element(c => ApplyColor(c.Text(city).FontSize(size), color));
            }
        });
    }

    private static void CustomerDate(IContainer container, ReportPdfDocument model)
    {
        var date = HebrewCustomerText.FormatReportDate(model.Cover.GeneratedAt);
        container.Row(row =>
        {
            row.AutoItem().Text("תאריך הדוח:").FontSize(9).FontColor(Colors.Grey.Darken2);
            row.AutoItem().PaddingRight(4).ContentFromLeftToRight()
                .Text(date).FontSize(9).FontFamily(FamilyLatin, FamilyHebrew).FontColor(Colors.Grey.Darken2);
        });
    }

    private static TextSpanDescriptor ApplyColor(TextSpanDescriptor span, string? color) =>
        string.IsNullOrWhiteSpace(color) ? span : span.FontColor(color);

    private static string Heading(string value) => value;

    private static void RegisterFont(string fileName, string family)
    {
        var resource = $"PropertyIntelligence.Infrastructure.Fonts.{fileName}";
        using var stream = typeof(QuestPdfReportRenderer).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded font {fileName} was not found.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        copy.Position = 0;
        _ = family;
        FontManager.RegisterFontFromStream(copy);
    }
}

using System.Globalization;
using System.Text.Json;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Primitives;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ChainTrace.Services.Reports.Pdf;

/// <summary>
/// Lays out a report with QuestPDF. Everything on the page comes from the report data, and the PDF
/// metadata dates are the generation time, so the same data renders to the same bytes. That is what
/// lets <c>verify</c> re-render a stored report and compare file hashes.
/// <para>
/// Licence: QuestPDF Community, which covers individuals, learning and organisations under USD 1M
/// revenue. Public-sector bodies are excluded from it and would need a paid licence (see ADR 0006).
/// </para>
/// </summary>
public sealed class QuestPdfReportRenderer : IReportRenderer
{
    private const string Sans = "Liberation Sans";
    private const string Mono = "Liberation Mono";
    private const string Ink = "#16181d";
    private const string Muted = "#545b69";
    private const string Rule = "#d4d8e0";
    private const string Shade = "#f2f4f7";

    private static readonly Lock Setup = new();
    private static bool configured;

    public string TemplateVersion => "report-pdf/1";

    public byte[] Render(ReadOnlySpan<byte> reportData)
    {
        EnsureConfigured();
        var model = ReportModel.Parse(reportData);
        var dataSha256 = Sha256Digest.ToHex(Sha256Digest.Compute(reportData));
        var text = ReportText.For(model.Language);
        var generatedAt = DateTimeOffset.Parse(model.GeneratedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

        var document = Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(style => style.FontFamily(Sans).FontSize(9).FontColor(Ink).LineHeight(1.25f));
            if (model.Language == "he")
            {
                page.ContentFromRightToLeft();
            }

            page.Header().PaddingBottom(8).BorderBottom(0.5f).BorderColor(Rule).Row(row =>
            {
                row.RelativeItem().Text(t =>
                {
                    t.Span("ChainTrace").Bold();
                    t.Span(" · " + text.Title).FontColor(Muted);
                });
                row.AutoItem().Text(t => Ltr(t, model.Case.Number).Bold());
            });

            page.Content().PaddingVertical(10).Column(column =>
            {
                column.Spacing(12);
                column.Item().Element(c => Cover(c, model, text));
                column.Item().Element(c => Section(c, text.ScopeTitle, inner => inner.Text(text.Scope)));
                column.Item().Element(c => Notes(c, model, text));
                column.Item().Element(c => EvidenceSection(c, model, text));
                column.Item().Element(c => Sources(c, model, text));
                column.Item().Element(c => Custody(c, model, text, dataSha256));
            });

            page.Footer().BorderTop(0.5f).BorderColor(Rule).PaddingTop(6).Column(footer =>
            {
                footer.Item().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                    t.Span(text.ReportId + ": ");
                    Ltr(t, model.ReportId).FontFamily(Mono);
                });
                footer.Item().Row(row =>
                {
                    row.RelativeItem().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.Span(text.DataHash + ": ");
                        Ltr(t, dataSha256).FontFamily(Mono);
                    });
                    row.AutoItem().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.Span(text.Page + " ");
                        t.CurrentPageNumber();
                        t.Span($" {text.Of} ");
                        t.TotalPages();
                    });
                });
            });
        }));

        return document
            .WithMetadata(new DocumentMetadata
            {
                Title = $"{model.Case.Number} · {text.Title}",
                Subject = model.Case.Title,
                Author = model.GeneratedBy.Name,
                Creator = "ChainTrace",
                Producer = "ChainTrace " + TemplateVersion,
                Keywords = "data-sha256:" + dataSha256,
                Language = model.Language,
                CreationDate = generatedAt,
                ModifiedDate = generatedAt,
            })
            .GeneratePdf();
    }

    private static void EnsureConfigured()
    {
        lock (Setup)
        {
            if (configured)
            {
                return;
            }

            QuestPDF.Settings.License = LicenseType.Community;
            // Only the embedded fonts: output must not depend on what the host has installed.
            QuestPDF.Settings.UseSystemFonts = false;
            QuestPDF.Settings.FontDiscoveryPath = null;
            QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
            var assembly = typeof(QuestPdfReportRenderer).Assembly;
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("ChainTrace.Fonts.", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                FontManager.RegisterFontFromStream(stream);
            }

            configured = true;
        }
    }

    // ---- sections ----

    private static void Cover(IContainer container, ReportModel model, ReportText text) =>
        container.Column(column =>
        {
            column.Spacing(6);
            column.Item().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(16).Bold());
                Ltr(t, model.Case.Number);
                t.Span(" · " + Free(model.Case.Title));
            });
            column.Item().Element(c => Facts(c,
            [
                (text.Status, t => t.Span(model.Case.Status)),
                (text.Opened, t => { Time(t, model.Case.CreatedAt); t.Span(" · " + model.Case.CreatedBy.Name); }),
                (text.Generated, t => { Time(t, model.GeneratedAt); t.Span(" · " + model.GeneratedBy.Name); }),
                (text.ReportId, t => Ltr(t, model.ReportId).FontFamily(Mono)),
            ]));
            if (model.Case.Description.Length > 0)
            {
                column.Item().Element(c => Section(c, text.Description, inner => inner.Text(Free(model.Case.Description)).AlignStart()));
            }
        });

    private static void Notes(IContainer container, ReportModel model, ReportText text) =>
        Section(container, text.Notes, inner => inner.Column(column =>
        {
            column.Spacing(8);
            if (model.Notes.Count == 0)
            {
                column.Item().Text(text.NoNotes).FontColor(Muted);
            }

            var numbers = model.Notes.Select((note, index) => (note.Id, Number: index + 1)).ToDictionary(p => p.Id, p => p.Number);
            foreach (var (note, index) in model.Notes.Select((note, index) => (note, index)))
            {
                column.Item().BorderLeft(2).BorderColor(note.CorrectsNoteId is null ? Rule : "#f59e0b").PaddingLeft(8).Column(n =>
                {
                    n.Item().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(8).FontColor(Muted));
                        t.Span($"N{index + 1} · ");
                        Time(t, note.CreatedAt);
                        t.Span(" · " + note.Author.Name);
                        if (note.CorrectsNoteId is { } corrected && numbers.TryGetValue(corrected, out var number))
                        {
                            t.Span($" · {text.Correction} N{number}");
                        }
                    });
                    n.Item().Text(Free(note.Body)).AlignStart();
                });
            }
        }));

    private static void EvidenceSection(IContainer container, ReportModel model, ReportText text) =>
        Section(container, text.Evidence, inner => inner.Column(column =>
        {
            column.Spacing(14);
            if (model.Evidence.Count == 0)
            {
                column.Item().Text(text.NoEvidence).FontColor(Muted);
            }

            foreach (var (item, index) in model.Evidence.Select((item, index) => (item, index)))
            {
                column.Item().Column(e =>
                {
                    e.Spacing(6);
                    e.Item().Text($"E{index + 1} · {Free(item.Label)}").Bold().FontSize(11);
                    e.Item().Element(c => Facts(c,
                    [
                        (text.Kind, t => t.Span(item.Kind)),
                        (text.Reference, t => Ltr(t, item.Reference ?? "—").FontFamily(Mono).BreakAnywhere()),
                        (text.Pinned, t => { Time(t, item.AddedAt); t.Span(" · " + item.AddedBy.Name); }),
                        (text.ContentHash, t => Ltr(t, item.ContentSha256).FontFamily(Mono)),
                    ]));
                    switch (item.Kind)
                    {
                        case "Trace":
                            e.Item().Element(c => Trace(c, ReportModel.Read<TraceContent>(item.Content), text));
                            break;
                        case "Address":
                            e.Item().Element(c => Address(c, ReportModel.Read<AddressContent>(item.Content), text));
                            break;
                        case "Transaction":
                            e.Item().Element(c => Transaction(c, ReportModel.Read<TransactionContent>(item.Content), text));
                            break;
                    }
                });
            }
        }));

    private static void Trace(IContainer container, TraceContent trace, ReportText text) =>
        container.Column(column =>
        {
            column.Spacing(6);
            column.Item().Element(c => Facts(c,
            [
                (text.Seed, t => Ltr(t, trace.Trace.Seed).FontFamily(Mono).BreakAnywhere()),
                (text.Depth, t => t.Span(trace.Trace.MaxDepth.ToString(CultureInfo.InvariantCulture))),
                (text.FanoutCap, t => t.Span(trace.Trace.FanoutCap.ToString(CultureInfo.InvariantCulture))),
                (text.Status, t => t.Span(trace.Trace.IsPartial ? text.Partial : text.Complete)),
            ]));
            if (trace.Nodes.Count > 0)
            {
                column.Item().Text(text.Graph).SemiBold();
                // The SVG is drawn left to right whatever the page direction.
                column.Item().ContentFromLeftToRight().AlignCenter().Width(300).Height(300).Svg(GraphSvg.Draw(trace));
                column.Item().Text(text.GraphLegend).FontSize(7.5f).FontColor(Muted);
            }

            column.Item().Element(c => TransferTable(c, trace.Edges, text));
        });

    private static void Address(IContainer container, AddressContent content, ReportText text) =>
        container.Column(column =>
        {
            column.Spacing(6);
            column.Item().Element(c => Facts(c,
            [
                (text.Address, t => Ltr(t, content.Address.Address).FontFamily(Mono)),
                (text.Kind, t => t.Span(content.Address.IsContract switch { true => "Contract", false => "EOA", null => text.Unknown })),
                (text.Activity, t =>
                {
                    if (content.Address.FirstSeenAt is { } first && content.Address.LastSeenAt is { } last)
                    {
                        Time(t, first);
                        t.Span(" – ");
                        Time(t, last);
                    }
                    else
                    {
                        t.Span(text.Unknown);
                    }
                }),
            ]));
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(2);
                    c.RelativeColumn(1);
                    c.RelativeColumn(1);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                });
                table.Header(h =>
                {
                    foreach (var title in new[] { text.Asset, text.In, text.Out, text.Received, text.Sent })
                    {
                        h.Cell().Element(HeaderCell).Text(title).SemiBold();
                    }
                });
                foreach (var total in content.Totals)
                {
                    var decimals = total.TokenContract is null ? 18 : total.Decimals;
                    table.Cell().Element(BodyCell).Text(t => Ltr(t, total.TokenContract is null ? "ETH" : $"{total.Symbol ?? "?"} {total.TokenContract}").BreakAnywhere());
                    table.Cell().Element(BodyCell).Text(total.TransfersIn.ToString(CultureInfo.InvariantCulture));
                    table.Cell().Element(BodyCell).Text(total.TransfersOut.ToString(CultureInfo.InvariantCulture));
                    table.Cell().Element(BodyCell).Text(t => Ltr(t, Units.Format(total.ReceivedRaw, decimals)));
                    table.Cell().Element(BodyCell).Text(t => Ltr(t, Units.Format(total.SentRaw, decimals)));
                }
            });
        });

    private static void Transaction(IContainer container, TransactionContent content, ReportText text) =>
        container.Column(column =>
        {
            column.Spacing(6);
            var tx = content.Transaction;
            column.Item().Element(c => Facts(c,
            [
                (text.Transaction, t => Ltr(t, tx.Hash).FontFamily(Mono).BreakAnywhere()),
                (text.Block, t => { Ltr(t, tx.BlockNumber.ToString(CultureInfo.InvariantCulture)); t.Span(" · "); Time(t, tx.BlockTime); }),
                (text.From, t => Ltr(t, tx.From ?? "—").FontFamily(Mono)),
                (text.To, t => Ltr(t, tx.To ?? "—").FontFamily(Mono)),
                (text.Value, t => Ltr(t, tx.ValueWei is { } v ? Units.Format(v, 18) + " ETH" : "—")),
                (text.Fee, t => Ltr(t, tx.FeeWei is { } f ? Units.Format(f, 18) + " ETH" : "—")),
                (text.Status, t => t.Span(tx.Status ?? text.Unknown)),
            ]));
            column.Item().Element(c => TransferTable(c, content.Transfers, text));
        });

    /// <summary>Two rows per transfer: the movement, then its transaction and source snapshots.</summary>
    private static void TransferTable(IContainer container, IReadOnlyList<EdgeModel> edges, ReportText text)
    {
        if (edges.Count == 0)
        {
            return;
        }

        container.Column(column =>
        {
            column.Item().PaddingBottom(4).Text($"{text.Transfers} ({edges.Count.ToString(CultureInfo.InvariantCulture)})").SemiBold();
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(28);
                    c.RelativeColumn(2.1f);
                    c.RelativeColumn(3);
                    c.RelativeColumn(3);
                    c.RelativeColumn(2.4f);
                });
                table.Header(h =>
                {
                    foreach (var title in new[] { "#", text.Time, text.From, text.To, text.Amount })
                    {
                        h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(7.5f);
                    }
                });
                foreach (var (edge, index) in edges.Select((edge, index) => (edge, index)))
                {
                    var shade = index % 2 == 0 ? "#ffffff" : Shade;
                    table.Cell().RowSpan(2).Background(shade).Element(BodyCell).Text((index + 1).ToString(CultureInfo.InvariantCulture)).FontSize(7.5f);
                    table.Cell().Background(shade).Element(BodyCell).Text(t => Time(t, edge.BlockTime).FontSize(7.5f));
                    table.Cell().Background(shade).Element(BodyCell).Text(t => Ltr(t, edge.From).FontFamily(Mono).FontSize(6.5f).BreakAnywhere());
                    table.Cell().Background(shade).Element(BodyCell).Text(t => Ltr(t, edge.To).FontFamily(Mono).FontSize(6.5f).BreakAnywhere());
                    table.Cell().Background(shade).Element(BodyCell).Text(t => Ltr(t, $"{Units.Format(edge.AmountRaw, Units.Decimals(edge))} {Units.Asset(edge)}").FontSize(7.5f));
                    table.Cell().ColumnSpan(4).Background(shade).PaddingHorizontal(3).PaddingBottom(3).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(6.5f).FontColor(Muted));
                        t.Span(text.Transaction + " ");
                        Ltr(t, edge.TxHash).FontFamily(Mono);
                        t.Span($" · {text.Block} ");
                        Ltr(t, edge.BlockNumber.ToString(CultureInfo.InvariantCulture));
                        t.Span($" · {text.Position} ");
                        Ltr(t, edge.Position).FontFamily(Mono);
                        if (edge.Evidence.Count > 0)
                        {
                            t.Span($" · {text.Sources}: ");
                            Ltr(t, string.Join(", ", edge.Evidence.Select(id => id[..8]))).FontFamily(Mono);
                        }
                    });
                }
            });
        });
    }

    private static void Sources(IContainer container, ReportModel model, ReportText text) =>
        Section(container, text.Sources, inner => inner.Column(column =>
        {
            if (model.Sources.Count == 0)
            {
                column.Item().Text(text.NoSources).FontColor(Muted);
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(2);
                    c.RelativeColumn(3);
                    c.RelativeColumn(4);
                });
                table.Header(h =>
                {
                    foreach (var title in new[] { text.Fetched, text.Detail, "SHA-256" })
                    {
                        h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(7.5f);
                    }
                });
                foreach (var source in model.Sources)
                {
                    table.Cell().Element(BodyCell).Text(t => Time(t, source.FetchedAt).FontSize(7.5f));
                    table.Cell().Element(BodyCell).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7f));
                        Ltr(t, source.Id).FontFamily(Mono).FontSize(6.5f);
                        t.Line(string.Empty);
                        Ltr(t, $"{source.Source} {source.Endpoint} · {text.Status200} {source.HttpStatus.ToString(CultureInfo.InvariantCulture)}");
                    });
                    table.Cell().Element(BodyCell).Text(t => Ltr(t, source.RawSha256).FontFamily(Mono).FontSize(6.5f).BreakAnywhere());
                }
            });
        }));

    private static void Custody(IContainer container, ReportModel model, ReportText text, string dataSha256)
    {
        var events = new List<(string When, string Event, string By, string Detail)>
        {
            (model.Case.CreatedAt, text.CaseOpened, model.Case.CreatedBy.Name, model.Case.Number),
        };
        events.AddRange(model.Evidence.Select((e, i) => (e.AddedAt, text.EvidencePinned, e.AddedBy.Name, $"E{i + 1} · SHA-256 {e.ContentSha256}")));
        events.AddRange(model.Notes.Select((n, i) => (n.CreatedAt, text.NoteWritten, n.Author.Name, $"N{i + 1}")));
        events.Add((model.GeneratedAt, text.ReportGenerated, model.GeneratedBy.Name, $"{text.DataHash} {dataSha256}"));
        // ISO 8601 UTC strings sort chronologically; ties keep insertion order (OrderBy is stable).
        var ordered = events.OrderBy(e => DateTimeOffset.Parse(e.When, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)).ToList();

        Section(container, text.Custody, inner => inner.Column(column =>
        {
            column.Spacing(6);
            column.Item().Text(text.CustodyIntro).FontColor(Muted);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(2.2f);
                    c.RelativeColumn(2);
                    c.RelativeColumn(2);
                    c.RelativeColumn(4);
                });
                table.Header(h =>
                {
                    foreach (var title in new[] { text.When, text.Event, text.By, text.Detail })
                    {
                        h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(7.5f);
                    }
                });
                foreach (var e in ordered)
                {
                    table.Cell().Element(BodyCell).Text(t => Time(t, e.When).FontSize(7.5f));
                    table.Cell().Element(BodyCell).Text(e.Event).FontSize(7.5f);
                    table.Cell().Element(BodyCell).Text(e.By).FontSize(7.5f);
                    table.Cell().Element(BodyCell).Text(t => Ltr(t, e.Detail).FontFamily(Mono).FontSize(6.5f).BreakAnywhere());
                }
            });
            column.Item().PaddingTop(6).Text(text.VerifyTitle).SemiBold();
            column.Item().Text(text.Verify.Replace("{id}", model.ReportId, StringComparison.Ordinal));
        }));
    }

    // ---- building blocks ----

    private static void Section(IContainer container, string title, Action<IContainer> body) =>
        container.Column(column =>
        {
            column.Spacing(4);
            column.Item().BorderBottom(0.5f).BorderColor(Rule).PaddingBottom(2).Text(title).FontSize(12).Bold();
            column.Item().Element(body);
        });

    private static void Facts(IContainer container, IReadOnlyList<(string Label, Action<TextDescriptor> Value)> facts) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(130);
                c.RelativeColumn();
            });
            foreach (var (label, value) in facts)
            {
                table.Cell().PaddingVertical(1.5f).Text(label).FontColor(Muted);
                table.Cell().PaddingVertical(1.5f).Text(value);
            }
        });

    private static IContainer HeaderCell(IContainer container) =>
        container.BorderBottom(0.75f).BorderColor(Muted).PaddingVertical(3).PaddingHorizontal(3);

    private static IContainer BodyCell(IContainer container) =>
        container.PaddingVertical(2).PaddingHorizontal(3);

    /// <summary>Hashes, addresses and numbers stay left to right inside Hebrew text.</summary>
    // Unicode bidi isolates (UAX #9). A left-to-right isolate keeps a hash, an amount or a date in
    // reading order inside a Hebrew line; span-level direction alone let "2026-12-01 09:00:00"
    // flip to "09:00:00 2026-12-01".
    private static TextSpanDescriptor Ltr(TextDescriptor text, string value) =>
        text.Span("\u2066" + value + "\u2069");

    // Investigators' own words: a first-strong isolate gives each text the direction of its first
    // letter, so an English note in a Hebrew report keeps its full stop at the end, and vice versa.
    private static string Free(string value) => "\u2068" + value + "\u2069";

    private static TextSpanDescriptor Time(TextDescriptor text, string iso)
    {
        var value = DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).UtcDateTime;
        return Ltr(text, value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
    }
}

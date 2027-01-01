using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using FleetPilot.Web.Api;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace FleetPilot.Web.Services
{
    /// <summary>Makes the PDF and Excel versions of a report.</summary>
    public static class ReportFiles
    {
        /// <summary>A column: its title, width in the PDF (cm), whether it is a number, and its value.</summary>
        private class Column<T>
        {
            public Column(string title, double width, bool number, string format, Func<T, object> value)
            {
                Title = title; Width = width; Number = number; Format = format; Value = value;
            }

            public readonly string Title;
            public readonly double Width;
            public readonly bool Number;
            public readonly string Format;
            public readonly Func<T, object> Value;

            public string Text(T row) => Value(row) is IFormattable f ? f.ToString(Format, null) : Convert.ToString(Value(row));
        }

        public static string Name(Report r, string extension)
        {
            var name = r is EntityReport e ? e.Title : "summary";
            var safe = new string(name.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
            return r.Kind.ToLowerInvariant() + "-" + safe + "-" + r.From.Replace("-", "") + "-" + r.To.Replace("-", "") + "." + extension;
        }

        public static byte[] Pdf(Report r, string company) =>
            r is EntityReport e ? Pdf(r, company, e.Shifts, Lines(e), e.Totals) : Pdf(r, company, ((SummaryReport)r).Rows, Rows(r), null);

        public static byte[] Excel(Report r)
        {
            using (var book = new XLWorkbook())
            {
                if (r is EntityReport e)
                {
                    AddTotals(book, e);
                    AddTable(book, "Shifts", e.Shifts, Lines(e));
                }
                else
                {
                    AddTable(book, r.Kind, ((SummaryReport)r).Rows, Rows(r));
                }
                using (var stream = new MemoryStream())
                {
                    book.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        // ---------- columns ----------

        private static Column<ReportShiftLine>[] Lines(EntityReport r) => new[]
        {
            new Column<ReportShiftLine>("Shift", 1.8, true, "0", s => s.ShiftId),
            new Column<ReportShiftLine>("In time", 3.6, false, "yyyy-MM-dd HH:mm", s => s.StartLocal),
            new Column<ReportShiftLine>("Out time", 3.6, false, "yyyy-MM-dd HH:mm", s => s.EndLocal ?? (object)"Active"),
            new Column<ReportShiftLine>(r.Kind == "Driver" ? "Vehicle" : "Driver", 6.6, false, null, s => s.Counterpart),
            new Column<ReportShiftLine>("Start km", 2.4, true, "#,##0", s => s.StartKm),
            new Column<ReportShiftLine>("End km", 2.4, true, "#,##0", s => s.EndKm),
            new Column<ReportShiftLine>("Km", 1.9, true, "#,##0", s => s.DistanceKm),
            new Column<ReportShiftLine>("Hours", 1.9, true, "0.00", s => s.Hours),
            new Column<ReportShiftLine>("Flagged", 2.0, false, null, s => s.IsFlagged ? "Yes" : ""),
        };

        private static Column<SummaryRow>[] Rows(Report r) => new[]
        {
            new Column<SummaryRow>(r.Kind == "Drivers" ? "Driver" : "Vehicle", 5.4, false, null, x => x.Name),
            new Column<SummaryRow>(r.Kind == "Drivers" ? "Licence" : "Model", 4.2, false, null, x => x.Detail),
            new Column<SummaryRow>("Shifts", 1.8, true, "0", x => x.Totals.Shifts),
            new Column<SummaryRow>("Completed", 2.4, true, "0", x => x.Totals.CompletedShifts),
            new Column<SummaryRow>("Hours", 2.0, true, "0.00", x => x.Totals.TotalHours),
            new Column<SummaryRow>("Km", 2.2, true, "#,##0", x => x.Totals.TotalKm),
            new Column<SummaryRow>("Hours / shift", 2.3, true, "0.00", x => x.Totals.AverageHoursPerShift),
            new Column<SummaryRow>("Km / shift", 2.1, true, "0.0", x => x.Totals.AverageKmPerShift),
            new Column<SummaryRow>("Km / hour", 2.0, true, "0.0", x => x.Totals.AverageKmPerHour),
            new Column<SummaryRow>("Flagged", 1.8, true, "0", x => x.Totals.FlaggedShifts),
        };

        private static List<Tuple<string, object, string>> Items(ReportTotals t) => new List<Tuple<string, object, string>>
        {
            Tuple.Create("Shifts", (object)t.Shifts, "0"),
            Tuple.Create("Completed shifts", (object)t.CompletedShifts, "0"),
            Tuple.Create("Total hours", (object)t.TotalHours, "0.00"),
            Tuple.Create("Total km", (object)t.TotalKm, "#,##0"),
            Tuple.Create("Hours per shift", (object)t.AverageHoursPerShift, "0.00"),
            Tuple.Create("Km per shift", (object)t.AverageKmPerShift, "0.0"),
            Tuple.Create("Km per hour", (object)t.AverageKmPerHour, "0.0"),
            Tuple.Create("Flagged shifts", (object)t.FlaggedShifts, "0"),
        };

        private static string Title(Report r) => r is EntityReport e ? r.Kind + " report: " + e.Title : r.Kind + " summary";

        private static string PeriodOf(Report r) => r.From + " to " + r.To + " · times in " + r.TimeZone;

        // ---------- PDF ----------

        private static byte[] Pdf<T>(Report r, string company, List<T> rows, Column<T>[] columns, ReportTotals totals)
        {
            PdfFonts.Register();
            var document = new Document();
            document.Styles["Normal"].Font.Name = "Arial";
            document.Styles["Normal"].Font.Size = 9;
            var section = document.AddSection();
            section.PageSetup = document.DefaultPageSetup.Clone();
            section.PageSetup.PageFormat = PageFormat.A4;
            section.PageSetup.Orientation = Orientation.Landscape;
            section.PageSetup.LeftMargin = section.PageSetup.RightMargin = section.PageSetup.TopMargin = Unit.FromCentimeter(1.5);
            section.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);

            section.AddParagraph(company).Format.Font.Color = Colors.Gray;
            var title = section.AddParagraph(Title(r));
            title.Format.Font.Size = 16;
            title.Format.Font.Bold = true;
            if (r is EntityReport e) section.AddParagraph(e.Subtitle);
            section.AddParagraph(PeriodOf(r)).Format.SpaceAfter = Unit.FromCentimeter(0.4);

            if (totals != null)
            {
                var items = Items(totals);
                var box = section.AddTable();
                box.Borders.Width = 0.5;
                box.Borders.Color = Colors.LightGray;
                foreach (var _ in items) box.AddColumn(Unit.FromCentimeter(26.2 / items.Count));
                var labels = box.AddRow();
                var values = box.AddRow();
                for (var i = 0; i < items.Count; i++)
                {
                    labels[i].AddParagraph(items[i].Item1).Format.Font.Color = Colors.Gray;
                    var value = values[i].AddParagraph(((IFormattable)items[i].Item2).ToString(items[i].Item3, null));
                    value.Format.Font.Size = 12;
                    value.Format.Font.Bold = true;
                }
                section.AddParagraph().Format.SpaceAfter = Unit.FromCentimeter(0.1);
            }

            var table = section.AddTable();
            table.Borders.Bottom.Width = 0.5;
            table.Borders.Bottom.Color = Colors.LightGray;
            table.TopPadding = table.BottomPadding = Unit.FromMillimeter(0.8);
            foreach (var c in columns)
                table.AddColumn(Unit.FromCentimeter(c.Width)).Format.Alignment = c.Number ? ParagraphAlignment.Right : ParagraphAlignment.Left;
            var header = table.AddRow();
            header.HeadingFormat = true; // repeated on every page
            header.Shading.Color = Colors.WhiteSmoke;
            header.Format.Font.Bold = true;
            for (var i = 0; i < columns.Length; i++) header[i].AddParagraph(columns[i].Title);
            foreach (var row in rows)
            {
                var line = table.AddRow();
                for (var i = 0; i < columns.Length; i++) line[i].AddParagraph(columns[i].Text(row));
            }
            if (rows.Count == 0) section.AddParagraph("Nothing in this period.");

            var footer = section.Footers.Primary.AddParagraph();
            footer.Format.Alignment = ParagraphAlignment.Right;
            footer.AddText("Generated " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") + " UTC · page ");
            footer.AddPageField();
            footer.AddText(" of ");
            footer.AddNumPagesField();

            var renderer = new PdfDocumentRenderer { Document = document };
            renderer.RenderDocument();
            using (var stream = new MemoryStream())
            {
                renderer.PdfDocument.Save(stream, false);
                return stream.ToArray();
            }
        }

        // ---------- Excel ----------

        private static void AddTotals(XLWorkbook book, EntityReport r)
        {
            var sheet = book.Worksheets.Add("Summary");
            sheet.Cell(1, 1).SetValue(Title(r)).Style.Font.SetBold().Font.SetFontSize(14);
            sheet.Cell(2, 1).SetValue(r.Subtitle);
            sheet.Cell(3, 1).SetValue(PeriodOf(r));
            var row = 5;
            foreach (var item in Items(r.Totals))
            {
                sheet.Cell(row, 1).SetValue(item.Item1).Style.Font.SetBold();
                sheet.Cell(row, 2).Value = item.Item2;
                sheet.Cell(row, 2).Style.NumberFormat.Format = item.Item3;
                row++;
            }
            sheet.Column(1).Width = 24;
            sheet.Column(2).Width = 14;
        }

        private static void AddTable<T>(XLWorkbook book, string name, List<T> rows, Column<T>[] columns)
        {
            var sheet = book.Worksheets.Add(name);
            for (var i = 0; i < columns.Length; i++)
            {
                sheet.Cell(1, i + 1).SetValue(columns[i].Title);
                sheet.Column(i + 1).Width = columns[i].Width * 4.5;
                for (var n = 0; n < rows.Count; n++)
                {
                    var cell = sheet.Cell(n + 2, i + 1);
                    var value = columns[i].Value(rows[n]);
                    if (value is string text) cell.SetValue(text); // as text, also when it looks like a number
                    else if (value != null) cell.Value = value;
                    if (value is DateTime) cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
                    else if (columns[i].Number) cell.Style.NumberFormat.Format = columns[i].Format;
                }
            }
            sheet.Range(1, 1, 1, columns.Length).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.LightGray);
            if (rows.Count > 0) sheet.Range(1, 1, rows.Count + 1, columns.Length).SetAutoFilter();
            sheet.SheetView.FreezeRows(1);
        }
    }
}

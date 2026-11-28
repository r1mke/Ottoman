using FluentAssertions;
using Ottoman.Application.Reports;
using Ottoman.Infrastructure.Reports;

namespace Ottoman.Api.IntegrationTests;

public class ReportPdfTests
{
    private static TableDto Table(string name) => new(
        "Termini",
        [new TableColumn("client", "Klijent", ColumnType.Text), new TableColumn("total", "Iznos", ColumnType.Money)],
        [new object?[] { name, 12.5m }]);

    [Theory]
    [InlineData("Đorđe 💈 Čaušević-Ž")]
    [InlineData("Ana ❤️ Marić")]
    [InlineData("Марко Петровић")]
    public void A_name_with_an_emoji_or_another_script_does_not_break_the_pdf(string name)
    {
        var file = new ReportExporter().Export(Table(name), ExportFormat.Pdf);

        file.Content.Take(4).Should().Equal("%PDF"u8.ToArray());
    }

    [Fact]
    public void Csv_and_excel_keep_the_original_text_and_only_the_pdf_drops_the_emoji()
    {
        ReportExporter.PdfSafe("Đorđe 💈 Čaušević-Ž").Should().Be("Đorđe ? Čaušević-Ž");
        ReportExporter.PdfSafe("Šećer ž").Should().Be("Šećer ž");
        System.Text.Encoding.UTF8.GetString(ReportExporter.Csv(Table("A 💈 B"))).Should().Contain("A 💈 B");
    }
}

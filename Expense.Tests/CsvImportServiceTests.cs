using System.Text;
using Expense.Api.Services;

namespace Expense.Tests;

public sealed class CsvImportServiceTests
{
    [Fact]
    public async Task ParseTransactionsAsync_UsesHeaderAliases_WhenMappingNotProvided()
    {
        var service = new CsvImportService();
        var csv = "Date,Description,Amount\n2026-01-01,Coffee Shop,4.50\n2026-01-02,Grocery Store,52.12\n";

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await service.ParseTransactionsAsync(
            stream,
            hasHeader: true,
            dateColumn: null,
            descriptionColumn: null,
            amountColumn: null);

        Assert.Equal(2, result.Rows.Count);
        Assert.Equal(0, result.SkippedCount);
        Assert.Equal("Coffee Shop", result.Rows[0].Description);
        Assert.Equal(4.50m, result.Rows[0].Amount);
    }

    [Fact]
    public async Task PreviewAsync_ReturnsRowsAndHeaders()
    {
        var service = new CsvImportService();
        var csv = "Posted Date,Merchant,Value\n2026-01-01,Coffee Shop,4.50\n";

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var preview = await service.PreviewAsync(stream, hasHeader: true, rowCount: 20);

        Assert.Equal(3, preview.Headers.Count);
        Assert.Single(preview.Rows);
        Assert.Equal("Coffee Shop", preview.Rows[0]["Merchant"]);
    }

    [Fact]
    public async Task ParseTransactionsAutoAsync_DetectsHeader_AndImportsAllRows()
    {
        var service = new CsvImportService();
        var csv = "Date,Description,Amount\n2026-01-01,Coffee Shop,4.50\n2026-01-02,Grocery Store,52.12\n";

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await service.ParseTransactionsAutoAsync(stream);

        Assert.True(result.HasHeaderDetected);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal(0, result.SkippedCount);
    }

    [Fact]
    public async Task ParseTransactionsAutoAsync_DetectsNoHeader_AndKeepsFirstDataRow()
    {
        var service = new CsvImportService();
        var csv = "2026-01-01,Coffee Shop,4.50\n2026-01-02,Grocery Store,52.12\n";

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await service.ParseTransactionsAutoAsync(stream);

        Assert.False(result.HasHeaderDetected);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal("Coffee Shop", result.Rows[0].Description);
    }

    [Fact]
    public async Task ParseTransactionsAutoAsync_ParsesMoneyInMoneyOutFormat()
    {
        var service = new CsvImportService();
        var csv = "Posting Date,Description,MONEY IN,MONEY OUT\n2025-11-01,Coffee Shop,,4.50\n2025-11-02,Salary,1200.00,\n";

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var result = await service.ParseTransactionsAutoAsync(stream);

        Assert.True(result.HasHeaderDetected);
        Assert.Equal(2, result.Rows.Count);
        Assert.Equal(-4.50m, result.Rows[0].Amount);
        Assert.Equal(1200.00m, result.Rows[1].Amount);
    }
}

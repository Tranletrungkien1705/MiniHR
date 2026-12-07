using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniHR.Controllers;
using MiniHR.Data;
using MiniHR.Services;
using Xunit;

namespace MiniHR.Tests;

public class ExportTests
{
    private static async Task<(AppDbContext db, IHrExportService svc, SqliteConnection conn)> NewExportSvcAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        await Seeder.SeedAsync(db);
        return (db, new HrExportService(db, tenant), conn);
    }

    [Fact]
    public async Task ExportExcel_ReturnsValidXlsxWithExpectedSheets()
    {
        var (db, svc, conn) = await NewExportSvcAsync();
        using (conn)
        await using (db)
        {
            var bytes = await svc.ExportExcelAsync();
            Assert.True(bytes.Length > 100);
            Assert.Equal(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, bytes[..4]);

            using var wb = new XLWorkbook(new MemoryStream(bytes));
            Assert.True(wb.Worksheets.Contains("Nhân viên"));
            Assert.True(wb.Worksheets.Contains("Phòng ban"));
            Assert.True(wb.Worksheets.Contains("Nghỉ phép"));
            Assert.True(wb.Worksheets.Contains("Bảng lương"));
            Assert.True(wb.Worksheets.First().Row(1).Cell(1).Style.Font.Bold);
        }
    }

    [Fact]
    public async Task ExportSummaryPdf_ReturnsValidPdfHeader()
    {
        var (db, svc, conn) = await NewExportSvcAsync();
        using (conn)
        await using (db)
        {
            var bytes = await svc.ExportSummaryPdfAsync();
            Assert.True(bytes.Length > 500);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        }
    }

    [Fact]
    public async Task ExportEmployeePayslipPdf_ValidEmployeeReturnsPdf_MissingReturns404()
    {
        var (db, svc, conn) = await NewExportSvcAsync();
        using (conn)
        await using (db)
        {
            var emp = await db.Employees.FirstAsync();
            var ctrl = new ExportController(svc);

            var okRes = Assert.IsType<FileContentResult>(await ctrl.ExportEmployeePayslip(emp.Id));
            Assert.Equal("application/pdf", okRes.ContentType);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(okRes.FileContents, 0, 5));

            var notFound = await ctrl.ExportEmployeePayslip(999999);
            Assert.IsType<NotFoundObjectResult>(notFound);
        }
    }
}

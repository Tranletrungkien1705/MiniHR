using Microsoft.AspNetCore.Mvc;
using MiniHR.Services;

namespace MiniHR.Controllers;

[ApiController]
[Route("api/v1/export")]
public class ExportController(IHrExportService exportSvc) : ControllerBase
{
    [HttpGet("hr.xlsx")]
    public async Task<IActionResult> ExportExcel()
    {
        var bytes = await exportSvc.ExportExcelAsync();
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"MiniHR-BaoCao-{DateTime.Today:yyyyMMdd}.xlsx");
    }

    [HttpGet("hr.pdf")]
    public async Task<IActionResult> ExportPdf()
    {
        var bytes = await exportSvc.ExportSummaryPdfAsync();
        return File(bytes, "application/pdf", $"MiniHR-BaoCao-{DateTime.Today:yyyyMMdd}.pdf");
    }

    [HttpGet("employees/{id:int}/payslip.pdf")]
    public async Task<IActionResult> ExportEmployeePayslip(int id)
    {
        var bytes = await exportSvc.ExportEmployeePayslipPdfAsync(id);
        if (bytes == null) return NotFound(new { error = "Không tìm thấy nhân viên." });
        return File(bytes, "application/pdf", $"PhieuLuong-NV{id}-{DateTime.Today:yyyyMM}.pdf");
    }
}

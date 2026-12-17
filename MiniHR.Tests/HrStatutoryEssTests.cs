using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MiniHR.Tests;

public sealed class HrStatutoryEssTests : IClassFixture<HrPlatformWebFactory>
{
    private readonly HrPlatformWebFactory _factory;

    public HrStatutoryEssTests(HrPlatformWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task HrSuite_StatutoryParams_And_D02LtExport_WorkEndToEnd()
    {
        using var client = _factory.CreateRoleClient("C&B", "Admin");

        var summary = await client.GetFromJsonAsync<JsonElement>("/api/v1/hr-suite/summary");
        Assert.Equal(2_340_000m, summary.GetProperty("statutory").GetProperty("referenceSalary").GetDecimal());
        Assert.Equal(46_800_000m, summary.GetProperty("statutory").GetProperty("bhxhBhytCap").GetDecimal());
        Assert.True(summary.GetProperty("statutory").GetProperty("mandatoryContract1MonthPlus").GetBoolean());
        Assert.True(summary.GetProperty("statutory").GetProperty("mandatoryPartTimeEligible").GetBoolean());

        var stat = await client.GetFromJsonAsync<JsonElement>("/api/v1/hr-suite/statutory-params");
        Assert.Equal(4_960_000m, stat.GetProperty("minWageRegion1").GetDecimal());
        Assert.Equal(4_410_000m, stat.GetProperty("minWageRegion2").GetDecimal());
        Assert.Equal(3_860_000m, stat.GetProperty("minWageRegion3").GetDecimal());
        Assert.Equal(3_450_000m, stat.GetProperty("minWageRegion4").GetDecimal());
        Assert.Equal(8.0m, stat.GetProperty("empBhxhRate").GetDecimal());
        Assert.Equal(1.5m, stat.GetProperty("empBhytRate").GetDecimal());
        Assert.Equal(1.0m, stat.GetProperty("empBhtnRate").GetDecimal());
        Assert.Equal(17.5m, stat.GetProperty("erBhxhRate").GetDecimal());
        Assert.Equal(3.0m, stat.GetProperty("erBhytRate").GetDecimal());
        Assert.Equal(1.0m, stat.GetProperty("erBhtnRate").GetDecimal());

        // Update statutory params & verify audit diff + persistence
        var updateResp = await client.PutAsJsonAsync("/api/v1/hr-suite/statutory-params", new
        {
            referenceSalary = 2_340_000m,
            bhxhCapMultiplier = 20,
            minWageRegion1 = 4_960_000m,
            minWageRegion2 = 4_410_000m,
            minWageRegion3 = 3_860_000m,
            minWageRegion4 = 3_450_000m,
            empBhxhRate = 8.0m,
            empBhytRate = 1.5m,
            empBhtnRate = 1.0m,
            erBhxhRate = 17.5m,
            erBhytRate = 3.0m,
            erBhtnRate = 1.0m,
            erTradeUnionRate = 2.0m,
            mandatoryContract1MonthPlus = true,
            mandatoryPartTimeEligible = true,
            mandatoryHouseholdOwner = true,
            personalDeduction = 11_000_000m,
            dependentDeduction = 4_400_000m,
            effectiveDate = "2025-07-01",
            legalBasis = "Luật BHXH 41/2024/QH15 (hiệu lực 01/07/2025)",
            note = "Xác nhận định mức kiểm thử tự động"
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updatedStat = await updateResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(updatedStat.GetProperty("auditEntries").GetArrayLength() >= 2);

        // Export Mẫu D02-LT CSV & TSV
        var csvResp = await client.GetAsync("/api/v1/hr-suite/d02-lt/export?period=2026-12&format=csv");
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        var csv = await csvResp.Content.ReadAsStringAsync();
        Assert.Contains("SoSoBHXH", csv);
        Assert.Contains("TM-BT-41/2024", csv);
        Assert.Contains("46800000", csv);

        var tsvResp = await client.GetAsync("/api/v1/hr-suite/d02-lt/export?period=2026-12&format=tsv");
        Assert.Equal(HttpStatusCode.OK, tsvResp.StatusCode);
        var tsv = await tsvResp.Content.ReadAsStringAsync();
        Assert.Contains("\t", tsv);
        Assert.Contains("NV0007", tsv);
    }

    [Fact]
    public async Task HrSuite_EssPinUnlock_And_LeaveSubmission_WorkEndToEnd()
    {
        using var client = _factory.CreateRoleClient("Nhân viên");

        var listBefore = await client.GetFromJsonAsync<JsonElement>("/api/v1/hr-suite/ess/requests");
        var initialCount = listBefore.GetProperty("items").GetArrayLength();
        Assert.True(initialCount >= 6);

        // Wrong PIN rejected (401)
        var wrongPin = await client.PostAsJsonAsync("/api/v1/hr-suite/ess/payslip/unlock", new
        {
            employeeCode = "NV0001",
            pin = "000000",
            period = "2026-12"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPin.StatusCode);

        // Invalid PIN format rejected (400)
        var badFormat = await client.PostAsJsonAsync("/api/v1/hr-suite/ess/payslip/unlock", new
        {
            employeeCode = "NV0001",
            pin = "abc",
            period = "2026-12"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badFormat.StatusCode);

        // Correct PIN returns ONLY personal payslip
        var okPin = await client.PostAsJsonAsync("/api/v1/hr-suite/ess/payslip/unlock", new
        {
            employeeCode = "NV0001",
            pin = "123456",
            period = "2026-12"
        });
        Assert.Equal(HttpStatusCode.OK, okPin.StatusCode);
        var slip = await okPin.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SELF_ONLY", slip.GetProperty("scope").GetString());
        Assert.True(slip.GetProperty("pinVerified").GetBoolean());
        Assert.Equal("NV0001", slip.GetProperty("employeeCode").GetString());
        Assert.True(slip.GetProperty("netSalary").GetDecimal() > 0m);
        Assert.StartsWith("****", slip.GetProperty("maskedBankAccount").GetString());

        // Submit new ESS leave request
        var createResp = await client.PostAsJsonAsync("/api/v1/hr-suite/ess/requests", new
        {
            employeeCode = "NV0002",
            requestType = "LEAVE",
            title = "Xin nghỉ phép năm cuối tháng 12",
            fromDate = "2026-12-28",
            toDate = "2026-12-29",
            quantity = 2,
            reason = "Việc gia đình cuối năm"
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("ESS-2026-", created.GetProperty("requestCode").GetString());

        var listAfter = await client.GetFromJsonAsync<JsonElement>("/api/v1/hr-suite/ess/requests");
        Assert.Equal(initialCount + 1, listAfter.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task HrSuite_PayrollThreeStepLockImmutability_And_BankBatchExport_WorkEndToEnd()
    {
        using var client = _factory.CreateRoleClient("C&B", "Admin");

        var locksResp = await client.GetFromJsonAsync<JsonElement>("/api/v1/hr-suite/payroll-locks");
        var items = locksResp.GetProperty("items").EnumerateArray().ToList();
        Assert.True(items.Count >= 4);

        var decRun = items.First(x => x.GetProperty("period").GetString() == "2026-12");
        var decId = decRun.GetProperty("id").GetString()!;
        Assert.Equal(1, decRun.GetProperty("approvalStep").GetInt32());
        Assert.True(decRun.GetProperty("varianceAlert").GetBoolean());
        Assert.True(decRun.GetProperty("variancePct").GetDecimal() > 10m);
        Assert.True(decRun.GetProperty("accountingJournal").GetArrayLength() >= 5);

        // Step 1 -> 2 (Kế toán trưởng)
        var step2Resp = await client.PostAsJsonAsync($"/api/v1/hr-suite/payroll-locks/{decId}/approve-step", new
        {
            actorName = "Lê Hoàng Cường (KTT)",
            note = "Đã đối chiếu 334/338"
        });
        Assert.Equal(HttpStatusCode.OK, step2Resp.StatusCode);
        var step2Json = await step2Resp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, step2Json.GetProperty("item").GetProperty("approvalStep").GetInt32());
        Assert.False(step2Json.GetProperty("item").GetProperty("isImmutableLocked").GetBoolean());

        // Step 2 -> 3 (Giám đốc khóa cứng SHA-256)
        var step3Resp = await client.PostAsJsonAsync($"/api/v1/hr-suite/payroll-locks/{decId}/approve-step", new
        {
            actorName = "Trịnh Minh Quân (GĐ)",
            note = "Khóa bất biến kỳ 2026-12"
        });
        Assert.Equal(HttpStatusCode.OK, step3Resp.StatusCode);
        var step3Json = await step3Resp.Content.ReadFromJsonAsync<JsonElement>();
        var lockedItem = step3Json.GetProperty("item");
        Assert.Equal(3, lockedItem.GetProperty("approvalStep").GetInt32());
        Assert.True(lockedItem.GetProperty("isImmutableLocked").GetBoolean());
        var shaHash = lockedItem.GetProperty("lockHash").GetString()!;
        Assert.Equal(64, shaHash.Length);
        Assert.True(lockedItem.GetProperty("auditEntries").GetArrayLength() >= 3);
        Assert.Equal(shaHash, step3Json.GetProperty("latestAuditDiff").GetProperty("after").GetProperty("lockHash").GetString());

        // Step 3 already locked -> attempting another approval returns 409 Conflict (Immutable!)
        var conflictResp = await client.PostAsJsonAsync($"/api/v1/hr-suite/payroll-locks/{decId}/approve-step", new { note = "Thử sửa lại" });
        Assert.Equal(HttpStatusCode.Conflict, conflictResp.StatusCode);

        // Bank batch CSV export (VCB & TCB)
        var vcbResp = await client.GetAsync($"/api/v1/hr-suite/payroll-locks/{decId}/bank-batch?bank=VCB");
        Assert.Equal(HttpStatusCode.OK, vcbResp.StatusCode);
        Assert.Equal("VCB", vcbResp.Headers.GetValues("X-Bank-Format").First());
        Assert.Equal(shaHash, vcbResp.Headers.GetValues("X-Payroll-Lock-Hash").First());
        var vcbCsv = await vcbResp.Content.ReadAsStringAsync();
        Assert.Contains("SoTaiKhoanHuong", vcbCsv);
        Assert.Contains("CHI LUONG THANG 2026-12", vcbCsv);
        Assert.Contains(shaHash[..16], vcbCsv);

        var tcbResp = await client.GetAsync($"/api/v1/hr-suite/payroll-locks/{decId}/bank-batch?bank=TCB");
        Assert.Equal(HttpStatusCode.OK, tcbResp.StatusCode);
        var tcbCsv = await tcbResp.Content.ReadAsStringAsync();
        Assert.Contains("BeneficiaryAccount", tcbCsv);
    }

    [Fact]
    public async Task HrSuite_Pit05Qtt_And_BatchCertIssuance_WorkEndToEnd()
    {
        using var client = _factory.CreateRoleClient("C&B");

        var pitBefore = await client.GetFromJsonAsync<JsonElement>("/api/v1/hr-suite/pit-05qtt?year=2026");
        var items = pitBefore.GetProperty("items").EnumerateArray().ToList();
        Assert.True(items.Count >= 8);

        var pending = items.Where(x => x.GetProperty("certStatus").GetString() != "ISSUED").Take(2).ToList();
        Assert.NotEmpty(pending);
        var pendingIds = pending.Select(x => x.GetProperty("id").GetString()!).ToList();

        // Check 11tr * 12 = 132tr personal deduction & 7-bracket details exist
        var ceo = items.First(x => x.GetProperty("employeeCode").GetString() == "NV0009");
        Assert.Equal(132_000_000m, ceo.GetProperty("personalDeductionAnnual").GetDecimal());
        Assert.Equal(2, ceo.GetProperty("dependentsCount").GetInt32());
        Assert.True(ceo.GetProperty("brackets").GetArrayLength() >= 4);

        // Batch issue ND 70 certificates for selected IDs
        var issueResp = await client.PostAsJsonAsync("/api/v1/hr-suite/pit-05qtt/batch-issue-cert", new
        {
            ids = pendingIds,
            taxYear = 2026,
            symbol = "1C26TVC"
        });
        Assert.Equal(HttpStatusCode.OK, issueResp.StatusCode);
        var issueJson = await issueResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(pendingIds.Count, issueJson.GetProperty("issuedCount").GetInt32());
        foreach (var issued in issueJson.GetProperty("items").EnumerateArray())
        {
            Assert.Equal("ISSUED", issued.GetProperty("certStatus").GetString());
            Assert.StartsWith("CT-ND70-2026-", issued.GetProperty("certSerial").GetString());
        }

        // Re-issuing same IDs skips them idempotently
        var repeatResp = await client.PostAsJsonAsync("/api/v1/hr-suite/pit-05qtt/batch-issue-cert", new
        {
            ids = pendingIds,
            taxYear = 2026
        });
        Assert.Equal(HttpStatusCode.OK, repeatResp.StatusCode);
        var repeatJson = await repeatResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, repeatJson.GetProperty("issuedCount").GetInt32());
        Assert.Equal(pendingIds.Count, repeatJson.GetProperty("skippedCount").GetInt32());
    }
}

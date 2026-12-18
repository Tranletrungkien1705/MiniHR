using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MiniHR.Services;
using Xunit;

namespace MiniHR.Tests;

public sealed class BiPulseAlertTests : IClassFixture<HrPlatformWebFactory>
{
    private readonly HrPlatformWebFactory _factory;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public BiPulseAlertTests(HrPlatformWebFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task BiPulseCrud_And_SendTest_GeneratesDigestAndUpdatesLastSent()
    {
        using var hrClient = _factory.CreateRoleClient("HR", "C&B");
        using var empClient = _factory.CreateRoleClient("Nhân viên");

        // Seeded pulses are available on GET
        var listResp = await hrClient.GetAsync("/api/v1/bi/pulses");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var listJson = await listResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.True(listJson.GetProperty("items").GetArrayLength() >= 3);

        // RBAC: employee cannot create pulse
        var empCreate = await empClient.PostAsJsonAsync("/api/v1/bi/pulses", new
        {
            name = "Unauthorized Pulse",
            pulseSchedule = "Daily",
            reportKey = "payroll_cost",
            cronExpr = "0 8 * * *",
            format = "Summary"
        });
        Assert.Equal(HttpStatusCode.Forbidden, empCreate.StatusCode);

        // Create PDF Pulse
        var createResp = await hrClient.PostAsJsonAsync("/api/v1/bi/pulses", new
        {
            name = "Pulse Kiểm thử CTC PDF",
            pulseSchedule = "Weekly",
            reportKey = "payroll_cost",
            cronExpr = "0 8 * * 1",
            format = "PDF",
            channels = new[] { "Email", "InApp" },
            recipients = new[] { "cfo@vinacore.vn", "hr@vinacore.vn" },
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        int pulseId = created.GetProperty("id").GetInt32();
        Assert.Equal("PDF", created.GetProperty("format").GetString());
        Assert.Equal("Weekly", created.GetProperty("pulseSchedule").GetString());

        // Validation error on invalid format
        var badResp = await hrClient.PostAsJsonAsync("/api/v1/bi/pulses", new
        {
            name = "Bad Format",
            pulseSchedule = "Weekly",
            reportKey = "payroll_cost",
            cronExpr = "0 8 * * 1",
            format = "DOCX"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);

        // Update Pulse to XLSX
        var updateResp = await hrClient.PutAsJsonAsync($"/api/v1/bi/pulses/{pulseId}", new
        {
            name = "Pulse Kiểm thử CTC XLSX",
            pulseSchedule = "Monthly",
            reportKey = "bhxh_pit",
            cronExpr = "0 9 25 * *",
            format = "XLSX",
            channels = new[] { "Email" },
            recipients = new[] { "ketoan@vinacore.vn" },
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updated = await updateResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal("XLSX", updated.GetProperty("format").GetString());
        Assert.Equal("Monthly", updated.GetProperty("pulseSchedule").GetString());

        // Send test digest
        var testResp = await hrClient.PostAsync($"/api/v1/bi/pulses/{pulseId}/send-test", null);
        Assert.Equal(HttpStatusCode.OK, testResp.StatusCode);
        var testJson = await testResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.True(testJson.GetProperty("ok").GetBoolean());
        Assert.Equal("TestSent", testJson.GetProperty("lastStatus").GetString());
        Assert.True(testJson.GetProperty("attachmentSizeBytes").GetInt32() > 0);
        Assert.True(testJson.GetProperty("digestSummary").GetProperty("headcount").GetInt32() > 0);
        Assert.True(testJson.GetProperty("digestSummary").GetProperty("highlights").GetArrayLength() >= 3);

        // Delete Pulse
        var delResp = await hrClient.DeleteAsync($"/api/v1/bi/pulses/{pulseId}");
        Assert.Equal(HttpStatusCode.OK, delResp.StatusCode);

        // Verify deleted
        var afterList = await hrClient.GetFromJsonAsync<JsonElement>("/api/v1/bi/pulses", JsonOpts);
        Assert.DoesNotContain(afterList.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetInt32() == pulseId);
    }

    [Fact]
    public async Task ThresholdAlertRules_EvaluateNow_TriggersEvents_RespectsCooldown_And_Acknowledges()
    {
        using var hrClient = _factory.CreateRoleClient("HR", "Admin");

        // Create rule for overtime_spike > 10h (seeded NV0015 has 38h in current month)
        var createResp = await hrClient.PostAsJsonAsync("/api/v1/bi/alert-rules", new
        {
            name = "Test OT Spike > 10h",
            metricKey = "overtime_spike",
            @operator = "gt",
            thresholdValue = 10m,
            cooldownMinutes = 120,
            severity = "Critical",
            channels = new[] { "InApp", "Email" },
            recipients = new[] { "hr@vinacore.vn" },
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        int ruleId = created.GetProperty("id").GetInt32();

        // Update threshold to 12h
        var updResp = await hrClient.PutAsJsonAsync($"/api/v1/bi/alert-rules/{ruleId}", new
        {
            name = "Test OT Spike > 12h",
            metricKey = "overtime_spike",
            @operator = "gt",
            thresholdValue = 12m,
            cooldownMinutes = 120,
            severity = "Critical",
            channels = new[] { "InApp" },
            recipients = new[] { "hr@vinacore.vn" },
            isActive = true
        });
        Assert.Equal(HttpStatusCode.OK, updResp.StatusCode);

        // First evaluate-now -> triggers 1 event
        var eval1 = await hrClient.PostAsJsonAsync("/api/v1/bi/alert-rules/evaluate-now", new { force = false, ruleId });
        Assert.Equal(HttpStatusCode.OK, eval1.StatusCode);
        var eval1Json = await eval1.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal(1, eval1Json.GetProperty("evaluatedCount").GetInt32());
        Assert.Equal(1, eval1Json.GetProperty("triggeredCount").GetInt32());
        var evId = eval1Json.GetProperty("triggeredEvents")[0].GetProperty("id").GetInt32();
        Assert.True(eval1Json.GetProperty("triggeredEvents")[0].GetProperty("observedValue").GetDecimal() >= 38m);

        // Immediate second evaluate-now with force=false -> respects cooldown (0 triggered)
        var eval2 = await hrClient.PostAsJsonAsync("/api/v1/bi/alert-rules/evaluate-now", new { force = false, ruleId });
        Assert.Equal(HttpStatusCode.OK, eval2.StatusCode);
        var eval2Json = await eval2.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal(0, eval2Json.GetProperty("triggeredCount").GetInt32());
        Assert.Equal("Cooldown", eval2Json.GetProperty("evaluations")[0].GetProperty("outcome").GetString());

        // List events filtered by ruleId
        var eventsResp = await hrClient.GetFromJsonAsync<JsonElement>($"/api/v1/bi/alert-rules/events?ruleId={ruleId}", JsonOpts);
        Assert.True(eventsResp.GetProperty("totalCount").GetInt32() >= 1);
        Assert.Contains(eventsResp.GetProperty("items").EnumerateArray(), e => e.GetProperty("id").GetInt32() == evId);

        // Acknowledge event
        var ackResp = await hrClient.PostAsync($"/api/v1/bi/alert-rules/events/{evId}/acknowledge", null);
        Assert.Equal(HttpStatusCode.OK, ackResp.StatusCode);
        var ackJson = await ackResp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
        Assert.Equal("Acknowledged", ackJson.GetProperty("eventItem").GetProperty("status").GetString());

        // Delete rule
        var delResp = await hrClient.DeleteAsync($"/api/v1/bi/alert-rules/{ruleId}");
        Assert.Equal(HttpStatusCode.OK, delResp.StatusCode);
    }

    [Fact]
    public void EvaluateCondition_HandlesPctChange_And_TestingEnvSkipsWorker()
    {
        var (matchedOver, pctOver, _) = BiPulseAlertService.EvaluateCondition("pctChange", 120m, 100m, 15m);
        Assert.True(matchedOver);
        Assert.Equal(20m, pctOver);

        var (matchedUnder, pctUnder, _) = BiPulseAlertService.EvaluateCondition("pctChange", 105m, 100m, 15m);
        Assert.False(matchedUnder);
        Assert.Equal(5m, pctUnder);

        var dbPath = Path.Combine(Path.GetTempPath(), $"minihr_testing_env_{Guid.NewGuid():N}.db");
        try
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SSO_AUTHORITY")))
                Environment.SetEnvironmentVariable("SSO_AUTHORITY", "https://minisso-pw2f.onrender.com");

            using var testingFactory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(b =>
                {
                    b.UseEnvironment("Testing");
                    b.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={dbPath}");
                });

            var hostedServices = testingFactory.Services.GetServices<IHostedService>();
            Assert.DoesNotContain(hostedServices, s => s is AlertEvaluationWorker);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniHR.Data;
using MiniHR.Models;

namespace MiniHR.Services;

public sealed record PulseUpsertReq(
    string? Name,
    string? PulseSchedule,
    string? ReportKey,
    string? CronExpr,
    string? Format,
    List<string>? Channels,
    string? ChannelsJson,
    List<string>? Recipients,
    string? RecipientsJson,
    string? FiltersJson,
    bool IsActive = true
);

public sealed record AlertRuleUpsertReq(
    string? Name,
    string? MetricKey,
    string? Operator,
    decimal ThresholdValue,
    int CooldownMinutes = 60,
    string? Severity = "Warning",
    List<string>? Channels = null,
    string? ChannelsJson = null,
    List<string>? Recipients = null,
    string? RecipientsJson = null,
    bool IsActive = true
);

public sealed record EvaluateNowReq(bool Force = false, int? RuleId = null);

public sealed record MetricSnapshot(
    string MetricKey,
    string Label,
    decimal ObservedValue,
    decimal? BaselineValue,
    string Unit,
    string DetailText,
    string PayloadJson
);

public sealed class BiPulseAlertService(
    AppDbContext db,
    ITenantContext tenant,
    IHrService hrSvc,
    IHrExportService exportSvc,
    ILogger<BiPulseAlertService> logger)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static readonly Dictionary<string, string> ScheduleMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["daily"] = "Daily",
        ["weekly"] = "Weekly",
        ["monthly"] = "Monthly",
        ["custom"] = "Custom"
    };

    private static readonly Dictionary<string, string> ReportKeyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["payroll_cost"] = "payroll_cost",
        ["bhxh_pit"] = "bhxh_pit",
        ["attendance_ot"] = "attendance_ot",
        ["hr_overview"] = "hr_overview"
    };

    private static readonly Dictionary<string, string> FormatMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pdf"] = "PDF",
        ["xlsx"] = "XLSX",
        ["summary"] = "Summary"
    };

    private static readonly Dictionary<string, string> MetricKeyMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["overtime_spike"] = "overtime_spike",
        ["attendance_drop"] = "attendance_drop",
        ["turnover_rate"] = "turnover_rate",
        ["payroll_variance"] = "payroll_variance"
    };

    private static readonly Dictionary<string, string> OperatorMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gt"] = "gt",
        ["lt"] = "lt",
        ["pctchange"] = "pctChange"
    };

    private static readonly Dictionary<string, string> SeverityMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["info"] = "Info",
        ["warning"] = "Warning",
        ["critical"] = "Critical"
    };

    public async Task<object> ListPulsesAsync(CancellationToken ct = default)
    {
        var rows = await db.ReportPulseSubscriptions.AsNoTracking()
            .OrderByDescending(x => x.IsActive)
            .ThenByDescending(x => x.UpdatedAtUtc)
            .ToListAsync(ct);

        return new { items = rows.Select(MapPulse).ToList(), totalCount = rows.Count };
    }

    public async Task<(int code, object body)> CreatePulseAsync(PulseUpsertReq req, string actor, CancellationToken ct = default)
    {
        var (ok, err, norm) = ValidateAndNormalizePulse(req);
        if (!ok) return (400, new { error = err });

        var now = DateTime.UtcNow;
        var entity = new ReportPulseSubscription
        {
            OrgId = tenant.OrgId,
            Name = norm.Name,
            PulseSchedule = norm.Schedule,
            ReportKey = norm.ReportKey,
            CronExpr = norm.CronExpr,
            Format = norm.Format,
            ChannelsJson = norm.ChannelsJson,
            RecipientsJson = norm.RecipientsJson,
            FiltersJson = norm.FiltersJson,
            IsActive = req.IsActive,
            LastStatus = "Pending",
            CreatedBy = actor,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.ReportPulseSubscriptions.Add(entity);
        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "CreateBiPulse",
            EntityName = "ReportPulseSubscription",
            EntityId = entity.ReportKey,
            Summary = $"Tạo lịch gửi báo cáo định kỳ '{entity.Name}' ({entity.PulseSchedule} · {entity.Format})",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return (200, MapPulse(entity));
    }

    public async Task<(int code, object body)> UpdatePulseAsync(int id, PulseUpsertReq req, string actor, CancellationToken ct = default)
    {
        var entity = await db.ReportPulseSubscriptions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return (404, new { error = "Không tìm thấy lịch gửi báo cáo Pulse." });

        var (ok, err, norm) = ValidateAndNormalizePulse(req);
        if (!ok) return (400, new { error = err });

        entity.Name = norm.Name;
        entity.PulseSchedule = norm.Schedule;
        entity.ReportKey = norm.ReportKey;
        entity.CronExpr = norm.CronExpr;
        entity.Format = norm.Format;
        entity.ChannelsJson = norm.ChannelsJson;
        entity.RecipientsJson = norm.RecipientsJson;
        entity.FiltersJson = norm.FiltersJson;
        entity.IsActive = req.IsActive;
        entity.UpdatedAtUtc = DateTime.UtcNow;

        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "UpdateBiPulse",
            EntityName = "ReportPulseSubscription",
            EntityId = entity.Id.ToString(),
            Summary = $"Cập nhật lịch gửi Pulse '{entity.Name}' ({entity.CronExpr} · {entity.Format})",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return (200, MapPulse(entity));
    }

    public async Task<(int code, object body)> DeletePulseAsync(int id, string actor, CancellationToken ct = default)
    {
        var entity = await db.ReportPulseSubscriptions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return (404, new { error = "Không tìm thấy lịch gửi báo cáo Pulse." });

        db.ReportPulseSubscriptions.Remove(entity);
        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "DeleteBiPulse",
            EntityName = "ReportPulseSubscription",
            EntityId = id.ToString(),
            Summary = $"Xóa lịch gửi Pulse '{entity.Name}'",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return (200, new { ok = true, id, message = $"Đã xóa lịch gửi '{entity.Name}'." });
    }

    public async Task<(int code, object body)> SendTestPulseAsync(int id, string actor, CancellationToken ct = default)
    {
        var sub = await db.ReportPulseSubscriptions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (sub == null) return (404, new { error = "Không tìm thấy lịch gửi báo cáo Pulse." });

        string? period = ExtractPeriodFromFilters(sub.FiltersJson);
        var dash = await hrSvc.DashboardAsync();
        var cost = await hrSvc.GetPayrollCostReportAsync(period);
        var bhxh = await hrSvc.GetBhxhPitSummaryAsync(cost.Period);

        int attachmentBytes = 0;
        string? attachmentName = null;
        if (string.Equals(sub.Format, "PDF", StringComparison.OrdinalIgnoreCase))
        {
            var pdfBytes = sub.ReportKey == "bhxh_pit"
                ? await exportSvc.ExportComplianceSummaryPdfAsync(cost.Period)
                : await exportSvc.ExportPayrollCostPdfAsync(cost.Period);
            attachmentBytes = pdfBytes.Length;
            attachmentName = $"MiniHR-Pulse-{sub.ReportKey}-{cost.Period}.pdf";
        }
        else if (string.Equals(sub.Format, "XLSX", StringComparison.OrdinalIgnoreCase))
        {
            var xlsxBytes = sub.ReportKey == "bhxh_pit"
                ? await exportSvc.ExportComplianceSummaryExcelAsync(cost.Period)
                : await exportSvc.ExportPayrollCostExcelAsync(cost.Period);
            attachmentBytes = xlsxBytes.Length;
            attachmentName = $"MiniHR-Pulse-{sub.ReportKey}-{cost.Period}.xlsx";
        }

        var nowUtc = DateTime.UtcNow;
        sub.LastSentAtUtc = nowUtc;
        sub.LastStatus = "TestSent";
        sub.UpdatedAtUtc = nowUtc;

        var channels = ParseStringList(sub.ChannelsJson);
        var recipients = ParseStringList(sub.RecipientsJson);

        var digestSummary = BuildDigestSummary(sub, dash, cost, bhxh);

        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "SendTestBiPulse",
            EntityName = "ReportPulseSubscription",
            EntityId = sub.Id.ToString(),
            Summary = $"Gửi thử Pulse '{sub.Name}' ({sub.Format}) tới {recipients.Count} người nhận",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return (200, new
        {
            ok = true,
            subscriptionId = sub.Id,
            name = sub.Name,
            reportKey = sub.ReportKey,
            format = sub.Format,
            sentAtUtc = nowUtc,
            lastStatus = sub.LastStatus,
            channels,
            recipients,
            attachmentName,
            attachmentSizeBytes = attachmentBytes,
            digestSummary,
            message = $"Đã gửi bản tin thử nghiệm '{sub.Name}' ({sub.Format}) tới {Math.Max(1, recipients.Count)} kênh/người nhận."
        });
    }

    public async Task<object> ListAlertRulesAsync(CancellationToken ct = default)
    {
        var rules = await db.ThresholdAlertRules.AsNoTracking()
            .OrderByDescending(r => r.IsActive)
            .ThenByDescending(r => r.UpdatedAtUtc)
            .ToListAsync(ct);

        return new { items = rules.Select(MapRule).ToList(), totalCount = rules.Count };
    }

    public async Task<(int code, object body)> CreateAlertRuleAsync(AlertRuleUpsertReq req, string actor, CancellationToken ct = default)
    {
        var (ok, err, norm) = ValidateAndNormalizeRule(req);
        if (!ok) return (400, new { error = err });

        var now = DateTime.UtcNow;
        var entity = new ThresholdAlertRule
        {
            OrgId = tenant.OrgId,
            Name = norm.Name,
            MetricKey = norm.MetricKey,
            Operator = norm.Operator,
            ThresholdValue = req.ThresholdValue,
            CooldownMinutes = Math.Clamp(req.CooldownMinutes, 1, 10080),
            Severity = norm.Severity,
            ChannelsJson = norm.ChannelsJson,
            RecipientsJson = norm.RecipientsJson,
            IsActive = req.IsActive,
            CreatedBy = actor,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.ThresholdAlertRules.Add(entity);
        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "CreateAlertRule",
            EntityName = "ThresholdAlertRule",
            EntityId = entity.MetricKey,
            Summary = $"Tạo quy tắc cảnh báo '{entity.Name}' ({entity.MetricKey} {entity.Operator} {entity.ThresholdValue})",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return (200, MapRule(entity));
    }

    public async Task<(int code, object body)> UpdateAlertRuleAsync(int id, AlertRuleUpsertReq req, string actor, CancellationToken ct = default)
    {
        var entity = await db.ThresholdAlertRules.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return (404, new { error = "Không tìm thấy quy tắc cảnh báo ngưỡng." });

        var (ok, err, norm) = ValidateAndNormalizeRule(req);
        if (!ok) return (400, new { error = err });

        entity.Name = norm.Name;
        entity.MetricKey = norm.MetricKey;
        entity.Operator = norm.Operator;
        entity.ThresholdValue = req.ThresholdValue;
        entity.CooldownMinutes = Math.Clamp(req.CooldownMinutes, 1, 10080);
        entity.Severity = norm.Severity;
        entity.ChannelsJson = norm.ChannelsJson;
        entity.RecipientsJson = norm.RecipientsJson;
        entity.IsActive = req.IsActive;
        entity.UpdatedAtUtc = DateTime.UtcNow;

        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "UpdateAlertRule",
            EntityName = "ThresholdAlertRule",
            EntityId = entity.Id.ToString(),
            Summary = $"Cập nhật quy tắc cảnh báo '{entity.Name}' ({entity.MetricKey} {entity.Operator} {entity.ThresholdValue})",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return (200, MapRule(entity));
    }

    public async Task<(int code, object body)> DeleteAlertRuleAsync(int id, string actor, CancellationToken ct = default)
    {
        var entity = await db.ThresholdAlertRules.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return (404, new { error = "Không tìm thấy quy tắc cảnh báo ngưỡng." });

        db.ThresholdAlertRules.Remove(entity);
        db.AuditLogs.Add(new AuditLog
        {
            OrgId = tenant.OrgId,
            Actor = actor,
            Action = "DeleteAlertRule",
            EntityName = "ThresholdAlertRule",
            EntityId = id.ToString(),
            Summary = $"Xóa quy tắc cảnh báo '{entity.Name}'",
            CreatedAt = VnTime.Now
        });
        await db.SaveChangesAsync(ct);

        return (200, new { ok = true, id, message = $"Đã xóa quy tắc '{entity.Name}'." });
    }

    public async Task<object> ListAlertEventsAsync(
        int? ruleId = null,
        string? severity = null,
        string? status = null,
        int page = 1,
        int pageSize = 15,
        CancellationToken ct = default)
    {
        var q = db.AlertHistoryEvents.AsNoTracking().AsQueryable();
        if (ruleId.HasValue && ruleId.Value > 0) q = q.Where(e => e.RuleId == ruleId.Value);
        if (!string.IsNullOrWhiteSpace(severity))
        {
            var sev = severity.Trim();
            q = q.Where(e => e.Severity == sev);
        }
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim();
            q = q.Where(e => e.Status == st);
        }

        int totalCount = await q.CountAsync(ct);
        int ps = pageSize is 15 or 25 or 50 ? pageSize : 15;
        int totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)ps));
        int curPage = Math.Clamp(page, 1, totalPages);

        var items = await q.OrderByDescending(e => e.TriggeredAtUtc)
            .ThenByDescending(e => e.Id)
            .Skip((curPage - 1) * ps)
            .Take(ps)
            .ToListAsync(ct);

        return new
        {
            items,
            page = curPage,
            pageSize = ps,
            totalCount,
            totalPages
        };
    }

    public async Task<(int code, object body)> AcknowledgeAlertEventAsync(int eventId, string actor, CancellationToken ct = default)
    {
        var ev = await db.AlertHistoryEvents.FirstOrDefaultAsync(e => e.Id == eventId, ct);
        if (ev == null) return (404, new { error = "Không tìm thấy sự kiện cảnh báo." });

        ev.Status = "Acknowledged";
        ev.AcknowledgedBy = actor;
        ev.AcknowledgedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        return (200, new { ok = true, eventItem = ev });
    }

    public async Task<object> EvaluateAlertRulesAsync(bool force, int? ruleId, string actor, CancellationToken ct = default)
    {
        var query = db.ThresholdAlertRules.Where(r => r.IsActive);
        if (ruleId.HasValue && ruleId.Value > 0)
            query = query.Where(r => r.Id == ruleId.Value);

        var rules = await query.OrderBy(r => r.Id).ToListAsync(ct);
        var nowUtc = DateTime.UtcNow;

        var snapshots = await ComputeAllMetricSnapshotsAsync(ct);
        var evaluations = new List<object>();
        var triggeredEvents = new List<AlertHistoryEvent>();

        foreach (var rule in rules)
        {
            if (!snapshots.TryGetValue(rule.MetricKey, out var snap))
            {
                snap = new MetricSnapshot(rule.MetricKey, rule.MetricKey, 0m, null, "", "Không có dữ liệu chỉ số.", "{}");
            }

            bool inCooldown = !force
                && rule.LastTriggeredAtUtc.HasValue
                && (nowUtc - rule.LastTriggeredAtUtc.Value).TotalMinutes < rule.CooldownMinutes;

            var (matched, evalValue, evalDesc) = EvaluateCondition(rule.Operator, snap.ObservedValue, snap.BaselineValue, rule.ThresholdValue);
            rule.LastEvaluatedAtUtc = nowUtc;
            rule.UpdatedAtUtc = nowUtc;

            string outcome;
            if (!matched)
            {
                outcome = "BelowThreshold";
            }
            else if (inCooldown)
            {
                outcome = "Cooldown";
            }
            else
            {
                outcome = "Triggered";
                rule.LastTriggeredAtUtc = nowUtc;
                var ev = new AlertHistoryEvent
                {
                    OrgId = tenant.OrgId,
                    RuleId = rule.Id,
                    RuleName = rule.Name,
                    MetricKey = rule.MetricKey,
                    Operator = rule.Operator,
                    ThresholdValue = rule.ThresholdValue,
                    ObservedValue = evalValue,
                    BaselineValue = snap.BaselineValue,
                    Severity = rule.Severity,
                    Status = "Triggered",
                    Message = $"{rule.Name}: {snap.DetailText} ({evalDesc}).",
                    PayloadJson = snap.PayloadJson,
                    TriggeredAtUtc = nowUtc
                };
                db.AlertHistoryEvents.Add(ev);
                triggeredEvents.Add(ev);
            }

            evaluations.Add(new
            {
                ruleId = rule.Id,
                ruleName = rule.Name,
                metricKey = rule.MetricKey,
                @operator = rule.Operator,
                thresholdValue = rule.ThresholdValue,
                observedValue = evalValue,
                baselineValue = snap.BaselineValue,
                unit = snap.Unit,
                outcome,
                detail = snap.DetailText
            });
        }

        if (triggeredEvents.Count > 0)
        {
            db.AuditLogs.Add(new AuditLog
            {
                OrgId = tenant.OrgId,
                Actor = actor,
                Action = "EvaluateBiAlerts",
                EntityName = "ThresholdAlertRule",
                EntityId = triggeredEvents.Count.ToString(),
                Summary = $"Đánh giá {rules.Count} quy tắc ngưỡng: kích hoạt {triggeredEvents.Count} cảnh báo mới",
                CreatedAt = VnTime.Now
            });
        }

        await db.SaveChangesAsync(ct);

        return new
        {
            ok = true,
            evaluatedAtUtc = nowUtc,
            evaluatedCount = rules.Count,
            triggeredCount = triggeredEvents.Count,
            metrics = snapshots.Values.ToList(),
            evaluations,
            triggeredEvents
        };
    }

    private async Task<Dictionary<string, MetricSnapshot>> ComputeAllMetricSnapshotsAsync(CancellationToken ct)
    {
        var today = VnTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);
        var curPeriod = VnTime.CurrentPeriod;

        // 1. overtime_spike: max monthly OT hours of an employee (or total OT hours if no per-emp)
        var monthOts = await db.OvertimeRequests.AsNoTracking()
            .Include(o => o.Employee)
            .Where(o => o.WorkDate >= monthStart && o.WorkDate < monthEnd && o.Status != OvertimeStatus.Rejected && o.Status != OvertimeStatus.Cancelled)
            .ToListAsync(ct);
        var topOt = monthOts
            .GroupBy(o => new { o.EmployeeId, Code = o.Employee?.Code ?? $"NV#{o.EmployeeId}", Name = o.Employee?.FullName ?? "" })
            .Select(g => new { g.Key.EmployeeId, g.Key.Code, g.Key.Name, Hours = g.Sum(x => x.Hours) })
            .OrderByDescending(x => x.Hours)
            .FirstOrDefault();
        decimal maxOtHours = topOt?.Hours ?? 0m;
        var otSnap = new MetricSnapshot(
            "overtime_spike",
            "Giờ làm thêm cao nhất tháng (OT Spike)",
            maxOtHours,
            20.0m,
            "giờ",
            topOt != null
                ? $"Nhân sự {topOt.Code} ({topOt.Name}) tích lũy {maxOtHours:0.#}h OT trong tháng {curPeriod}"
                : $"Chưa ghi nhận giờ OT trong tháng {curPeriod}",
            JsonSerializer.Serialize(new { period = curPeriod, employeeCode = topOt?.Code, hours = maxOtHours }, WebJson));

        // 2. attendance_drop: attendance presence rate %
        var activeEmps = await db.Employees.AsNoTracking()
            .Where(e => !e.IsDeleted && e.Status == EmpStatus.Active)
            .CountAsync(ct);
        var latestAttDate = await db.Attendances.AsNoTracking()
            .OrderByDescending(a => a.WorkDate)
            .Select(a => (DateTime?)a.WorkDate)
            .FirstOrDefaultAsync(ct);
        decimal attRate = 100m;
        int presentCount = 0;
        int totalAttRows = 0;
        if (latestAttDate.HasValue)
        {
            var attRows = await db.Attendances.AsNoTracking()
                .Where(a => a.WorkDate == latestAttDate.Value)
                .ToListAsync(ct);
            totalAttRows = attRows.Count;
            presentCount = attRows.Count(a => a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.Late);
            int denom = Math.Max(1, Math.Max(activeEmps, totalAttRows));
            attRate = Math.Round(presentCount * 100m / denom, 2);
        }
        var attSnap = new MetricSnapshot(
            "attendance_drop",
            "Tỷ lệ chuyên cần hiện diện",
            attRate,
            95.0m,
            "%",
            $"Ngày {(latestAttDate ?? today):yyyy-MM-dd}: {presentCount}/{Math.Max(activeEmps, totalAttRows)} nhân sự có mặt ({attRate:0.##}%)",
            JsonSerializer.Serialize(new { date = (latestAttDate ?? today).ToString("yyyy-MM-dd"), presentCount, activeEmps, ratePct = attRate }, WebJson));

        // 3. turnover_rate: resigned / total employees %
        var allEmps = await db.Employees.AsNoTracking()
            .Select(e => new { e.IsDeleted, e.Status })
            .ToListAsync(ct);
        int totalEmpCount = allEmps.Count;
        int resignedCount = allEmps.Count(e => e.IsDeleted || e.Status == EmpStatus.Resigned);
        decimal turnoverPct = totalEmpCount > 0 ? Math.Round(resignedCount * 100m / totalEmpCount, 2) : 0m;
        var turnoverSnap = new MetricSnapshot(
            "turnover_rate",
            "Tỷ lệ nghỉ việc (Turnover Rate)",
            turnoverPct,
            5.0m,
            "%",
            $"{resignedCount}/{totalEmpCount} hồ sơ đã nghỉ việc hoặc lưu trữ ({turnoverPct:0.##}%)",
            JsonSerializer.Serialize(new { resignedCount, totalEmpCount, turnoverPct }, WebJson));

        // 4. payroll_variance: latest vs previous payroll run TotalEmployerCost (or TotalGross)
        var runs = await db.PayrollRuns.AsNoTracking()
            .OrderByDescending(r => r.Period)
            .Take(2)
            .ToListAsync(ct);
        decimal latestCost = runs.Count > 0 ? (runs[0].TotalEmployerCost > 0 ? runs[0].TotalEmployerCost : runs[0].TotalGross) : 0m;
        decimal prevCost = runs.Count > 1 ? (runs[1].TotalEmployerCost > 0 ? runs[1].TotalEmployerCost : runs[1].TotalGross) : latestCost;
        decimal variancePct = prevCost > 0 ? Math.Round(Math.Abs((latestCost - prevCost) / prevCost * 100m), 2) : 0m;
        var payrollSnap = new MetricSnapshot(
            "payroll_variance",
            "Biến động Quỹ lương CTC giữa 2 kỳ",
            latestCost,
            prevCost,
            "VNĐ",
            runs.Count >= 2
                ? $"Kỳ {runs[0].Period} ({latestCost:N0}đ) so với kỳ {runs[1].Period} ({prevCost:N0}đ): biến động {variancePct:0.##}%"
                : $"Kỳ {runs.FirstOrDefault()?.Period ?? curPeriod}: tổng quỹ {latestCost:N0}đ (chưa có kỳ trước để đối chiếu)",
            JsonSerializer.Serialize(new { latestPeriod = runs.FirstOrDefault()?.Period, latestCost, prevPeriod = runs.Skip(1).FirstOrDefault()?.Period, prevCost, variancePct }, WebJson));

        return new Dictionary<string, MetricSnapshot>(StringComparer.OrdinalIgnoreCase)
        {
            ["overtime_spike"] = otSnap,
            ["attendance_drop"] = attSnap,
            ["turnover_rate"] = turnoverSnap,
            ["payroll_variance"] = payrollSnap
        };
    }

    public static (bool matched, decimal effectiveObserved, string description) EvaluateCondition(
        string op,
        decimal observed,
        decimal? baseline,
        decimal threshold)
    {
        if (string.Equals(op, "pctChange", StringComparison.OrdinalIgnoreCase))
        {
            decimal pct = (baseline.HasValue && baseline.Value != 0m)
                ? Math.Round(Math.Abs((observed - baseline.Value) / baseline.Value * 100m), 2)
                : Math.Round(Math.Abs(observed), 2);
            return (pct > threshold, pct, $"Biến động {pct:0.##}% vs ngưỡng {threshold:0.##}%");
        }

        if (string.Equals(op, "lt", StringComparison.OrdinalIgnoreCase))
        {
            return (observed < threshold, observed, $"Giá trị {observed:0.##} < ngưỡng {threshold:0.##}");
        }

        return (observed > threshold, observed, $"Giá trị {observed:0.##} > ngưỡng {threshold:0.##}");
    }

    private (bool ok, string err, (string Name, string Schedule, string ReportKey, string CronExpr, string Format, string ChannelsJson, string RecipientsJson, string FiltersJson) norm)
        ValidateAndNormalizePulse(PulseUpsertReq req)
    {
        var schedKey = (req.PulseSchedule ?? "Weekly").Trim();
        if (!ScheduleMap.TryGetValue(schedKey, out var schedule))
            return (false, "PulseSchedule phải là Daily, Weekly, Monthly hoặc Custom.", default);

        var repKeyRaw = (req.ReportKey ?? "payroll_cost").Trim();
        if (!ReportKeyMap.TryGetValue(repKeyRaw, out var reportKey))
            return (false, "ReportKey không hợp lệ (payroll_cost | bhxh_pit | attendance_ot | hr_overview).", default);

        var fmtRaw = (req.Format ?? "PDF").Trim();
        if (!FormatMap.TryGetValue(fmtRaw, out var format))
            return (false, "Format phải là PDF, XLSX hoặc Summary.", default);

        var cron = string.IsNullOrWhiteSpace(req.CronExpr)
            ? schedule switch { "Daily" => "0 8 * * 1-5", "Monthly" => "0 9 25 * *", _ => "0 8 * * 1" }
            : req.CronExpr.Trim();

        if (cron.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 5)
            return (false, "Biểu thức Cron phải gồm tối thiểu 5 thành phần (VD: '0 8 * * 1').", default);

        var channels = NormalizeStringList(req.Channels, req.ChannelsJson, ["Email", "InApp"]);
        var recipients = NormalizeStringList(req.Recipients, req.RecipientsJson, []);
        var filtersJson = string.IsNullOrWhiteSpace(req.FiltersJson) ? "{}" : req.FiltersJson.Trim();

        var name = string.IsNullOrWhiteSpace(req.Name)
            ? $"Pulse {reportKey} ({schedule} · {format})"
            : req.Name.Trim();

        return (true, "", (
            name,
            schedule,
            reportKey,
            cron,
            format,
            JsonSerializer.Serialize(channels, WebJson),
            JsonSerializer.Serialize(recipients, WebJson),
            filtersJson
        ));
    }

    private (bool ok, string err, (string Name, string MetricKey, string Operator, string Severity, string ChannelsJson, string RecipientsJson) norm)
        ValidateAndNormalizeRule(AlertRuleUpsertReq req)
    {
        var mkRaw = (req.MetricKey ?? "overtime_spike").Trim();
        if (!MetricKeyMap.TryGetValue(mkRaw, out var metricKey))
            return (false, "MetricKey không hợp lệ (overtime_spike | attendance_drop | turnover_rate | payroll_variance).", default);

        var opRaw = (req.Operator ?? "gt").Trim();
        if (!OperatorMap.TryGetValue(opRaw, out var op))
            return (false, "Operator phải là gt, lt hoặc pctChange.", default);

        var sevRaw = (req.Severity ?? "Warning").Trim();
        if (!SeverityMap.TryGetValue(sevRaw, out var severity))
            return (false, "Severity phải là Info, Warning hoặc Critical.", default);

        if (req.ThresholdValue < 0m)
            return (false, "ThresholdValue không được âm.", default);

        var channels = NormalizeStringList(req.Channels, req.ChannelsJson, ["InApp", "Email"]);
        var recipients = NormalizeStringList(req.Recipients, req.RecipientsJson, []);
        var name = string.IsNullOrWhiteSpace(req.Name)
            ? $"Cảnh báo {metricKey} ({op} {req.ThresholdValue:0.##})"
            : req.Name.Trim();

        return (true, "", (
            name,
            metricKey,
            op,
            severity,
            JsonSerializer.Serialize(channels, WebJson),
            JsonSerializer.Serialize(recipients, WebJson)
        ));
    }

    private List<string> NormalizeStringList(List<string>? list, string? rawJson, string[] fallback)
    {
        if (list != null && list.Count > 0)
        {
            return list.Select(s => s?.Trim() ?? "").Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        if (!string.IsNullOrWhiteSpace(rawJson))
        {
            var trimmed = rawJson.Trim();
            if (trimmed.StartsWith('['))
            {
                try
                {
                    var parsed = JsonSerializer.Deserialize<List<string>>(trimmed, WebJson);
                    if (parsed != null)
                        return parsed.Select(s => s?.Trim() ?? "").Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                }
                catch (JsonException ex)
                {
                    logger.LogWarning(ex, "Invalid JSON array in pulse/alert payload, falling back to delimiter split.");
                }
            }
            return trimmed.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        return [.. fallback];
    }

    private List<string> ParseStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, WebJson) ?? [];
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Failed to deserialize pulse/alert string list JSON.");
            return [];
        }
    }

    private string? ExtractPeriodFromFilters(string? filtersJson)
    {
        if (string.IsNullOrWhiteSpace(filtersJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(filtersJson);
            if (doc.RootElement.TryGetProperty("period", out var pEl) && pEl.ValueKind == JsonValueKind.String)
                return pEl.GetString();
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Failed to parse pulse FiltersJson.");
        }
        return null;
    }

    private static object BuildDigestSummary(ReportPulseSubscription sub, HrDash dash, PayrollCostReportDto cost, BhxhPitSummaryDto bhxh)
        => new
        {
            period = cost.Period,
            reportKey = sub.ReportKey,
            headcount = dash.Headcount,
            onLeave = dash.OnLeave,
            pendingLeaves = dash.PendingLeaves,
            pendingOvertimes = dash.PendingOvertimes,
            totalGross = cost.TotalGross,
            totalNet = cost.TotalNet,
            totalCtc = cost.TotalCtc,
            totalEmployerIns = cost.TotalEmployerIns,
            totalPitTax = bhxh.TotalPitTax,
            eligibleBhxhCount = bhxh.EligibleCount,
            presentCount = cost.PresentCount,
            lateCount = cost.LateCount,
            absentCount = cost.AbsentCount,
            highlights = new[]
            {
                $"Quân số đang làm việc: {dash.Headcount} NV (nghỉ phép: {dash.OnLeave})",
                $"Tổng chi phí nhân sự CTC kỳ {cost.Period}: {cost.TotalCtc:N0} VNĐ",
                $"BHXH/BHYT/BHTN DN đóng: {cost.TotalEmployerIns:N0} VNĐ · Thuế TNCN: {bhxh.TotalPitTax:N0} VNĐ",
                $"Chuyên cần kỳ {cost.Period}: {cost.PresentCount} đúng giờ · {cost.LateCount} muộn · {cost.AbsentCount} vắng"
            }
        };

    private object MapPulse(ReportPulseSubscription x) => new
    {
        x.Id,
        x.Name,
        x.PulseSchedule,
        x.ReportKey,
        x.CronExpr,
        x.Format,
        x.ChannelsJson,
        channels = ParseStringList(x.ChannelsJson),
        x.RecipientsJson,
        recipients = ParseStringList(x.RecipientsJson),
        x.FiltersJson,
        x.LastSentAtUtc,
        x.LastStatus,
        x.IsActive,
        x.CreatedBy,
        x.CreatedAtUtc,
        x.UpdatedAtUtc
    };

    private object MapRule(ThresholdAlertRule x) => new
    {
        x.Id,
        x.Name,
        x.MetricKey,
        x.Operator,
        x.ThresholdValue,
        x.CooldownMinutes,
        x.Severity,
        x.ChannelsJson,
        channels = ParseStringList(x.ChannelsJson),
        x.RecipientsJson,
        recipients = ParseStringList(x.RecipientsJson),
        x.IsActive,
        x.LastEvaluatedAtUtc,
        x.LastTriggeredAtUtc,
        x.CreatedBy,
        x.CreatedAtUtc,
        x.UpdatedAtUtc
    };
}

public sealed class AlertEvaluationWorker(
    IServiceScopeFactory scopeFactory,
    IHostEnvironment env,
    ILogger<AlertEvaluationWorker> logger) : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan EvalInterval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (env.IsEnvironment("Testing"))
        {
            logger.LogInformation("AlertEvaluationWorker skipped in Testing environment.");
            return;
        }

        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await EvaluateAllOrgsOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "AlertEvaluationWorker sweep failed.");
            }

            try
            {
                await Task.Delay(EvalInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task EvaluateAllOrgsOnceAsync(CancellationToken ct)
    {
        using var rootScope = scopeFactory.CreateScope();
        var rootDb = rootScope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Hai tiến trình cùng quét thì mỗi cảnh báo ghi hai lần: xếp hàng, tiến trình sau thấy LastTriggeredAtUtc nên bỏ qua.
        await using var sweepLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(rootDb.Database.GetConnectionString() ?? "", "minihr-alerts", ct);
        var orgIds = await rootDb.Orgs.AsNoTracking().Select(o => o.Id).ToListAsync(ct);

        foreach (var orgId in orgIds)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var orgScope = scopeFactory.CreateScope();
                var tenant = orgScope.ServiceProvider.GetRequiredService<ITenantContext>();
                tenant.OrgId = orgId;
                var svc = orgScope.ServiceProvider.GetRequiredService<BiPulseAlertService>();
                await svc.EvaluateAlertRulesAsync(force: false, ruleId: null, actor: "AlertEvaluationWorker", ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "AlertEvaluationWorker failed for Org {OrgId}.", orgId);
            }
        }
    }
}

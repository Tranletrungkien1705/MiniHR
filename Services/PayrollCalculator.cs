namespace MiniHR.Services;

public sealed record PayrollCalcInput(
    decimal BaseSalary,
    decimal InsuranceSalary = 0m,
    int WageRegion = 1,
    int DependentsCount = 0,
    decimal StandardDays = 26m,
    decimal UnpaidDays = 0m,
    decimal OtHours150 = 0m,
    decimal OtHours200 = 0m,
    decimal OtHours300 = 0m,
    decimal CommissionAmount = 0m,
    decimal MealAllowance = 0m,
    decimal TaxableAllowances = 0m,
    decimal OtherDeduction = 0m,
    bool ForceInsExempt = false
);

public sealed record PitBracketLine(int Bracket, string RangeLabel, decimal RatePct, decimal TaxableSlice, decimal TaxAmount);

public sealed record PayrollCalcResult(
    decimal ContractBaseSalary,
    decimal InsuranceSalary,
    int WageRegion,
    int DependentsCount,
    decimal StandardDays,
    decimal PaidDays,
    decimal UnpaidDays,
    decimal BaseSalaryProRata,
    decimal HourlyRate,
    decimal OvertimeHours,
    decimal OvertimePay,
    decimal ExemptOtAmount,
    decimal CommissionAmount,
    decimal MealAllowance,
    decimal TaxableAllowances,
    decimal ExemptAllowances,
    decimal AllowanceTotal,
    decimal GrossPay,
    bool InsEligible,
    decimal BhxhBhytBase,
    decimal BhtnBase,
    decimal BhxhEmp,
    decimal BhytEmp,
    decimal BhtnEmp,
    decimal TotalEmpIns,
    decimal PersonalDeduction,
    decimal DependentDeduction,
    decimal TaxableIncome,
    decimal AssessableIncome,
    decimal PitTax,
    decimal OtherDeduction,
    decimal Deduction,
    decimal Net,
    decimal BhxhEr,
    decimal BhytEr,
    decimal BhtnEr,
    decimal TradeUnionEr,
    decimal TotalEmployerIns,
    decimal TotalEmployerCost,
    List<PitBracketLine> PitBrackets
);

/// <summary>
/// Động cơ tính lương chuẩn Việt Nam 2024–2026:
/// Pro-rata công chuẩn 26, OT 150%/200%/300% + phần vượt miễn thuế, hoa hồng, phụ cấp ăn ca miễn thuế tối đa 730k,
/// BHXH/BHYT trần 46.800.000đ (20×2.340.000đ), BHTN trần 20×LTTV vùng I–IV (NĐ 74/2024), miễn đóng khi nghỉ >= 14 ngày KL,
/// giảm trừ gia cảnh 11M + 4.4M/NPT, thuế TNCN lũy tiến 7 bậc, NSDLĐ 23.5% (17.5% + 3% + 1% + 2% KPCĐ).
/// </summary>
public static class PayrollCalculator
{
    public const decimal ReferenceBaseSalary = 2_340_000m;
    public const decimal BhxhBhytCap = 20m * ReferenceBaseSalary; // 46,800,000đ
    public const decimal MealTaxExemptLimit = 730_000m;
    public const decimal PersonalDeductionAmount = 11_000_000m;
    public const decimal DependentDeductionAmount = 4_400_000m;

    public static decimal MinWageForRegion(int region) => region switch
    {
        1 => 4_960_000m,
        2 => 4_410_000m,
        3 => 3_860_000m,
        4 => 3_450_000m,
        _ => 4_960_000m
    };

    public static PayrollCalcResult Calculate(PayrollCalcInput input)
    {
        decimal stdDays = input.StandardDays > 0m ? input.StandardDays : 26m;
        decimal baseSalary = Math.Max(0m, input.BaseSalary);
        decimal rawInsSalary = input.InsuranceSalary > 0m ? input.InsuranceSalary : baseSalary;
        int region = input.WageRegion is >= 1 and <= 4 ? input.WageRegion : 1;
        int deps = Math.Max(0, input.DependentsCount);
        decimal unpaid = Math.Clamp(input.UnpaidDays, 0m, stdDays);
        decimal paidDays = Math.Max(0m, stdDays - unpaid);

        decimal baseProRata = unpaid == 0m
            ? Math.Round(baseSalary, 0)
            : Math.Round(baseSalary * paidDays / stdDays, 0);

        decimal hourlyRate = stdDays > 0m ? baseSalary / (stdDays * 8m) : 0m;
        decimal ot150 = Math.Max(0m, input.OtHours150);
        decimal ot200 = Math.Max(0m, input.OtHours200);
        decimal ot300 = Math.Max(0m, input.OtHours300);
        decimal otHours = ot150 + ot200 + ot300;
        decimal otPay = Math.Round((ot150 * 1.5m + ot200 * 2.0m + ot300 * 3.0m) * hourlyRate, 0);
        decimal exemptOt = Math.Round((ot150 * 0.5m + ot200 * 1.0m + ot300 * 2.0m) * hourlyRate, 0);

        decimal commission = Math.Max(0m, Math.Round(input.CommissionAmount, 0));
        decimal meal = Math.Max(0m, Math.Round(input.MealAllowance, 0));
        decimal taxableAllowances = Math.Max(0m, Math.Round(input.TaxableAllowances, 0));
        decimal exemptAllowances = Math.Min(meal, MealTaxExemptLimit);

        decimal allowanceTotal = otPay + commission + meal + taxableAllowances;
        decimal grossPay = baseProRata + allowanceTotal;

        bool insEligible = !input.ForceInsExempt && unpaid < 14m && rawInsSalary > 0m && paidDays > 0m;
        decimal bhxhBhytBase = insEligible ? Math.Min(rawInsSalary, BhxhBhytCap) : 0m;
        decimal bhtnCap = 20m * MinWageForRegion(region);
        decimal bhtnBase = insEligible ? Math.Min(rawInsSalary, bhtnCap) : 0m;

        decimal bhxhEmp = Math.Round(bhxhBhytBase * 0.08m, 0);
        decimal bhytEmp = Math.Round(bhxhBhytBase * 0.015m, 0);
        decimal bhtnEmp = Math.Round(bhtnBase * 0.01m, 0);
        decimal totalEmpIns = bhxhEmp + bhytEmp + bhtnEmp;

        decimal taxableIncome = Math.Max(0m, grossPay - exemptAllowances - exemptOt);
        decimal personalDed = PersonalDeductionAmount;
        decimal dependentDed = deps * DependentDeductionAmount;
        decimal assessableIncome = Math.Max(0m, taxableIncome - totalEmpIns - personalDed - dependentDed);

        var (pitTax, brackets) = CalculatePitDetailed(assessableIncome);
        decimal otherDed = Math.Max(0m, Math.Round(input.OtherDeduction, 0));
        decimal rawDeduction = totalEmpIns + pitTax + otherDed;
        decimal deduction = Math.Min(grossPay, rawDeduction);
        decimal net = grossPay - deduction;

        decimal bhxhEr = Math.Round(bhxhBhytBase * 0.175m, 0);
        decimal bhytEr = Math.Round(bhxhBhytBase * 0.03m, 0);
        decimal bhtnEr = Math.Round(bhtnBase * 0.01m, 0);
        decimal tradeUnionEr = Math.Round(bhxhBhytBase * 0.02m, 0);
        decimal totalErIns = bhxhEr + bhytEr + bhtnEr + tradeUnionEr;
        decimal totalCost = grossPay + totalErIns;

        return new PayrollCalcResult(
            ContractBaseSalary: Math.Round(baseSalary, 0),
            InsuranceSalary: Math.Round(rawInsSalary, 0),
            WageRegion: region,
            DependentsCount: deps,
            StandardDays: stdDays,
            PaidDays: paidDays,
            UnpaidDays: unpaid,
            BaseSalaryProRata: baseProRata,
            HourlyRate: Math.Round(hourlyRate, 2),
            OvertimeHours: otHours,
            OvertimePay: otPay,
            ExemptOtAmount: exemptOt,
            CommissionAmount: commission,
            MealAllowance: meal,
            TaxableAllowances: taxableAllowances,
            ExemptAllowances: exemptAllowances,
            AllowanceTotal: allowanceTotal,
            GrossPay: grossPay,
            InsEligible: insEligible,
            BhxhBhytBase: bhxhBhytBase,
            BhtnBase: bhtnBase,
            BhxhEmp: bhxhEmp,
            BhytEmp: bhytEmp,
            BhtnEmp: bhtnEmp,
            TotalEmpIns: totalEmpIns,
            PersonalDeduction: personalDed,
            DependentDeduction: dependentDed,
            TaxableIncome: taxableIncome,
            AssessableIncome: assessableIncome,
            PitTax: pitTax,
            OtherDeduction: otherDed,
            Deduction: deduction,
            Net: net,
            BhxhEr: bhxhEr,
            BhytEr: bhytEr,
            BhtnEr: bhtnEr,
            TradeUnionEr: tradeUnionEr,
            TotalEmployerIns: totalErIns,
            TotalEmployerCost: totalCost,
            PitBrackets: brackets
        );
    }

    public static (decimal totalTax, List<PitBracketLine> brackets) CalculatePitDetailed(decimal assessable)
    {
        var specs = new (int Level, string Label, decimal From, decimal? To, decimal Rate)[]
        {
            (1, "Đến 5 triệu", 0m, 5_000_000m, 0.05m),
            (2, "Trên 5 – 10 triệu", 5_000_000m, 10_000_000m, 0.10m),
            (3, "Trên 10 – 18 triệu", 10_000_000m, 18_000_000m, 0.15m),
            (4, "Trên 18 – 32 triệu", 18_000_000m, 32_000_000m, 0.20m),
            (5, "Trên 32 – 52 triệu", 32_000_000m, 52_000_000m, 0.25m),
            (6, "Trên 52 – 80 triệu", 52_000_000m, 80_000_000m, 0.30m),
            (7, "Trên 80 triệu", 80_000_000m, null, 0.35m)
        };

        var lines = new List<PitBracketLine>();
        decimal total = 0m;
        foreach (var s in specs)
        {
            decimal slice = 0m;
            if (assessable > s.From)
            {
                decimal upper = s.To.HasValue ? Math.Min(assessable, s.To.Value) : assessable;
                slice = Math.Max(0m, upper - s.From);
            }
            decimal tax = slice * s.Rate;
            total += tax;
            lines.Add(new PitBracketLine(s.Level, s.Label, s.Rate * 100m, Math.Round(slice, 0), Math.Round(tax, 0)));
        }
        return (Math.Round(total, 0), lines);
    }
}

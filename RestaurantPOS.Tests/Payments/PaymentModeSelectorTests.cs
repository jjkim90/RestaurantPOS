using Microsoft.Extensions.Configuration;
using RestaurantPOS.WPF.Infrastructure.Payments;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace RestaurantPOS.Tests.Payments;

/// <summary>결제 방식 선택: 토스 모드 로컬 설정 유무 × Payments:Mode(A5).</summary>
public sealed class PaymentModeSelectorTests
{
    private static (PaymentMode Mode, List<string> Warnings) Select(IDictionary<string, string?> settings)
    {
        var sink = new WarningSink();
        using var logger = new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(sink).CreateLogger();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return (PaymentModeSelector.Select(configuration, logger), sink.Warnings);
    }

    [Theory]
    [InlineData(null, null, PaymentMode.Demo)]
    [InlineData("true", null, PaymentMode.Toss)]
    [InlineData("True", null, PaymentMode.Toss)]
    [InlineData("false", null, PaymentMode.Demo)]
    [InlineData(null, "Auto", PaymentMode.Demo)]
    [InlineData("true", "Auto", PaymentMode.Toss)]
    [InlineData("true", "Demo", PaymentMode.Demo)]
    [InlineData("true", "demo", PaymentMode.Demo)]
    [InlineData(null, "Toss", PaymentMode.Toss)]
    [InlineData("false", "Toss", PaymentMode.Toss)]
    public void 토스_모드_설정이_있거나_Toss면_토스_없거나_Demo면_데모다(string? enabled, string? mode, PaymentMode expected)
    {
        var (selected, warnings) = Select(new Dictionary<string, string?>
        {
            [PaymentModeSelector.TossModeKey] = enabled,
            [PaymentModeSelector.ModeKey] = mode
        });

        Assert.Equal(expected, selected);
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData("yes", null, PaymentMode.Demo)]
    [InlineData("true", "Real", PaymentMode.Toss)]
    [InlineData(null, "Real", PaymentMode.Demo)]
    public void 해석할_수_없는_값은_경고하고_기본_규칙을_따른다(string? enabled, string? mode, PaymentMode expected)
    {
        var (selected, warnings) = Select(new Dictionary<string, string?>
        {
            [PaymentModeSelector.TossModeKey] = enabled,
            [PaymentModeSelector.ModeKey] = mode
        });

        Assert.Equal(expected, selected);
        Assert.Single(warnings);
    }

    [Fact]
    public void WPF_설정에_남은_토스_키로는_토스_모드가_켜지지_않고_값_없이_경고만_남는다()
    {
        const string clientKey = "test_ck_legacy_marker";
        const string secretKey = "test_sk_legacy_marker";

        var (selected, warnings) = Select(new Dictionary<string, string?>
        {
            ["TossPayments:ClientKey"] = clientKey,
            ["TossPayments:SecretKey"] = secretKey
        });

        Assert.Equal(PaymentMode.Demo, selected);
        var warning = Assert.Single(warnings);
        Assert.Contains("User Secrets", warning);
        Assert.DoesNotContain(clientKey, warning);
        Assert.DoesNotContain(secretKey, warning);
    }

    [Fact]
    public void 템플릿처럼_빈_토스_키_항목은_경고하지_않는다()
    {
        var (_, warnings) = Select(new Dictionary<string, string?>
        {
            ["TossPayments:ClientKey"] = "",
            ["TossPayments:SecretKey"] = "",
            ["TossPayments:IsTestMode"] = "true"
        });

        Assert.Empty(warnings);
    }

    private sealed class WarningSink : ILogEventSink
    {
        public List<string> Warnings { get; } = new();

        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Level >= LogEventLevel.Warning)
                Warnings.Add(logEvent.RenderMessage());
        }
    }
}

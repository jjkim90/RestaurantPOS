using Microsoft.Extensions.Configuration;
using Serilog;

namespace RestaurantPOS.WPF.Infrastructure.Payments
{
    public enum PaymentMode
    {
        /// <summary>결제창 없이 바로 승인되는 데모 결제(<c>demo_</c> 키). 승인 서버를 띄우지 않는다.</summary>
        Demo,

        /// <summary>로컬 승인 서버를 거친 토스 테스트 결제.</summary>
        Toss
    }

    /// <summary>
    /// 결제 방식 선택. 로컬 설정 <c>PaymentServer:Enabled=true</c>가 있으면 토스 테스트 결제, 없으면 데모 결제다.
    /// <c>Payments:Mode</c>(Demo | Toss)를 적으면 그 값이 우선한다. clone이나 릴리스 zip에는 이 설정이 없어 데모로 동작한다.
    /// </summary>
    public static class PaymentModeSelector
    {
        public const string ModeKey = "Payments:Mode";

        public const string TossModeKey = "PaymentServer:Enabled";

        public static PaymentMode Select(IConfiguration configuration, ILogger logger)
        {
            // 예전 방식처럼 WPF 설정에 토스 키를 넣어 둔 경우. 쓰지 않고 지우라고만 알린다(값은 남기지 않는다).
            if (HasValue(configuration, "TossPayments:ClientKey") || HasValue(configuration, "TossPayments:SecretKey") ||
                HasValue(configuration, "TossPayments:SecurityKey"))
            {
                logger.Warning("appsettings.json의 TossPayments 키는 쓰지 않습니다. 토스 키는 승인 서버의 User Secrets에만 두고 이 항목은 지우세요.");
            }

            var mode = configuration[ModeKey]?.Trim();
            if (string.Equals(mode, "Demo", StringComparison.OrdinalIgnoreCase))
                return PaymentMode.Demo;
            if (string.Equals(mode, "Toss", StringComparison.OrdinalIgnoreCase))
                return PaymentMode.Toss;
            if (!string.IsNullOrEmpty(mode) && !string.Equals(mode, "Auto", StringComparison.OrdinalIgnoreCase))
                logger.Warning("알 수 없는 {Key} 값 {Mode}, Auto로 처리합니다.", ModeKey, mode);

            var enabled = configuration[TossModeKey]?.Trim();
            if (string.IsNullOrEmpty(enabled))
                return PaymentMode.Demo;
            if (bool.TryParse(enabled, out var on))
                return on ? PaymentMode.Toss : PaymentMode.Demo;

            logger.Warning("{Key} 값 {Value}을 해석하지 못해 데모 결제로 실행합니다(true 또는 false).", TossModeKey, enabled);
            return PaymentMode.Demo;
        }

        private static bool HasValue(IConfiguration configuration, string key) => !string.IsNullOrWhiteSpace(configuration[key]);
    }
}

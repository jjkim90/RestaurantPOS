namespace RestaurantPOS.Tests.Infrastructure
{
    /// <summary>FlowDocument 같은 WPF 문서 객체는 STA 스레드에서 만들어야 해서, 그런 테스트는 여기서 돌린다.</summary>
    public static class StaThread
    {
        public static void Run(Action action)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
    }
}

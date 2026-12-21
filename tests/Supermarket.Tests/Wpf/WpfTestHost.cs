using System.Windows;
using System.Windows.Threading;
using Supermarket.WPF;

namespace Supermarket.Tests.Wpf;

internal static class WpfTestHost
{
    private static readonly Lazy<Dispatcher> UiDispatcher = new(StartDispatcher);

    public static void Run(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Dispatch(action).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    }

    public static void RunInteractive(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        // Chỉ dùng khi Debug Selected Tests; người kiểm tra đóng cửa sổ để kết thúc test.
        Dispatch(action).GetAwaiter().GetResult();
    }

    private static Task Dispatch(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        UiDispatcher.Value.BeginInvoke(() =>
        {
            try
            {
                action();
                completion.TrySetResult();
            }
            catch (Exception error)
            {
                // Exception của assertion phải trả về xUnit, không được làm chết Dispatcher chung.
                completion.TrySetException(error);
            }
        });
        return completion.Task;
    }

    private static Dispatcher StartDispatcher()
    {
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                // WPF chỉ cho một Application mỗi test process; mọi test UI dùng chung STA này.
                var app = new App();
                app.InitializeComponent();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                ready.SetResult(Dispatcher.CurrentDispatcher);
                Dispatcher.Run();
            }
            catch (Exception error)
            {
                ready.TrySetException(error);
            }
        }) { IsBackground = true, Name = "WPF test dispatcher" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    }
}

using System.Windows.Controls;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Supermarket.Tests.Wpf;

// Chỉ dùng trong Test Project để kiểm tra plumbing MVVM trước khi có tác vụ nghiệp vụ thật.
[Xunit.Collection("WPF dispatcher")]
public sealed class AsyncCommandFixtureTests
{
    [Xunit.Fact]
    public async Task BoundCommandDisablesWhileRunningAndNotifiesWhenFinished()
    {
        var gate = NewGate();
        var fixture = new CommandFixture(token => gate.Task.WaitAsync(token));
        Button? button = null;
        Task? execution = null;
        var changes = new List<string?>();

        WpfTestHost.Run(() =>
        {
            button = BoundButton(fixture);
            fixture.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
            execution = fixture.RunCommand.ExecuteAsync(null);
            Xunit.Assert.False(button.IsEnabled);
            Xunit.Assert.False(fixture.RunCommand.CanExecute(null));
            Xunit.Assert.Equal(1, fixture.RunCount);
        });

        gate.SetResult();
        await execution!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
        WpfTestHost.Run(() =>
        {
            Xunit.Assert.Equal(1, fixture.RunCount);
            Xunit.Assert.Equal("Hoàn thành", fixture.Status);
            Xunit.Assert.Contains(nameof(CommandFixture.Status), changes);
            Xunit.Assert.True(button!.IsEnabled);
            Xunit.Assert.True(fixture.RunCommand.CanExecute(null));
        });
    }

    [Xunit.Fact]
    public async Task BoundCommandReportsErrorWithoutLeavingUiDisabled()
    {
        var gate = NewGate();
        var fixture = new CommandFixture(async token =>
        {
            await gate.Task.WaitAsync(token);
            throw new InvalidOperationException("Lỗi fixture");
        });
        Task? execution = null;
        WpfTestHost.Run(() =>
        {
            var button = BoundButton(fixture);
            execution = fixture.RunCommand.ExecuteAsync(null);
            Xunit.Assert.False(button.IsEnabled);
        });

        gate.SetResult();
        await execution!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
        WpfTestHost.Run(() =>
        {
            Xunit.Assert.Equal("Lỗi fixture", fixture.ErrorMessage);
            Xunit.Assert.True(fixture.RunCommand.CanExecute(null));
        });
    }

    [Xunit.Fact]
    public async Task CancellationStopsFixtureAndAllowsAnotherExecution()
    {
        var gate = NewGate();
        var fixture = new CommandFixture(token => gate.Task.WaitAsync(token));
        Task? execution = null;
        WpfTestHost.Run(() =>
        {
            _ = BoundButton(fixture);
            execution = fixture.RunCommand.ExecuteAsync(null);
            Xunit.Assert.True(fixture.RunCommand.CanBeCanceled);
            fixture.RunCommand.Cancel();
        });

        await execution!.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
        WpfTestHost.Run(() =>
        {
            Xunit.Assert.Equal("Đã hủy", fixture.Status);
            Xunit.Assert.True(fixture.RunCommand.CanExecute(null));
            Xunit.Assert.Equal(1, fixture.RunCount);
        });
    }

    private static TaskCompletionSource NewGate() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Button BoundButton(CommandFixture fixture)
    {
        var button = new Button { DataContext = fixture };
        button.SetBinding(Button.CommandProperty, new Binding(nameof(CommandFixture.RunCommand)));
        Xunit.Assert.False(BindingOperations.GetBindingExpression(button, Button.CommandProperty)!.HasError);
        return button;
    }

    private sealed class CommandFixture : ObservableObject
    {
        private readonly Func<CancellationToken, Task> _work;
        private string? _status;
        private string? _errorMessage;

        public int RunCount { get; private set; }
        public string? Status
        {
            get => _status;
            private set => SetProperty(ref _status, value);
        }
        public string? ErrorMessage
        {
            get => _errorMessage;
            private set => SetProperty(ref _errorMessage, value);
        }
        public IAsyncRelayCommand RunCommand { get; }

        public CommandFixture(Func<CancellationToken, Task> work)
        {
            _work = work;
            RunCommand = new AsyncRelayCommand(RunAsync);
        }

        private async Task RunAsync(CancellationToken token)
        {
            RunCount++;
            Status = "Đang chạy";
            ErrorMessage = null;
            try
            {
                await _work(token);
                Status = "Hoàn thành";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Status = "Đã hủy";
            }
            catch (Exception error)
            {
                ErrorMessage = error.Message;
                Status = "Có lỗi";
            }
        }
    }
}

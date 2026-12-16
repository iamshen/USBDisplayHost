using System.Windows.Threading;

namespace UsbDisplayHost.Rendering.Images;

// WPF 解码器会为调用线程创建 Dispatcher。按用途复用进程级后台线程，
// 让导入大图与实时设备帧互不阻塞，设备重连也不重建消息窗口。
internal sealed class StaDecodeWorker(string name)
{
    private readonly object sync = new();
    private Task<Dispatcher>? startup;

    public async Task<T> RunAsync<T>(Func<T> decode, CancellationToken token)
    {
        Task<Dispatcher> ready;
        lock (sync)
        {
            token.ThrowIfCancellationRequested();
            if (startup is null || startup.IsFaulted || startup is { IsCompletedSuccessfully: true, Result.HasShutdownStarted: true })
            {
                var source = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
                var thread = new Thread(() => Run(source)) { IsBackground = true, Name = name };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                startup = source.Task;
            }
            ready = startup;
        }

        var dispatcher = await ready.ConfigureAwait(false);
        // 取消只撤销排队中的工作。开始后必须等解码结束才能释放输入流。
        return await dispatcher.InvokeAsync(decode, DispatcherPriority.Normal, token).Task.ConfigureAwait(false);
    }

    private static void Run(TaskCompletionSource<Dispatcher> source)
    {
        try
        {
            source.SetResult(Dispatcher.CurrentDispatcher);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            source.SetException(exception);
            return;
        }
        Dispatcher.Run();
    }
}

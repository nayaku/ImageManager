namespace ImageManager.ViewModels
{
    /// <summary>
    /// 进度条组件
    /// </summary>
    /// <remarks>如果处理失败或者用户取消，则运行取消函数，否则运行成功处理函数。</remarks>
    /// <param name="processFunc">处理</param>
    /// <param name="doneAction">成功处理</param>
    /// <param name="cancelFunc">取消</param>
    public class ProgressViewModel(Action cancelAction, CancellationToken token) : Screen
    {
        private bool _isDoingCleanUp => token.IsCancellationRequested;

        /// <summary>
        /// 进度条，0-100
        /// </summary>
        public double Progress { get; set; }

        /// <summary>
        /// 消息
        /// </summary>
        public string Message { get; set; } = "";

        public bool AllowClose { get; set; }

        public string Title => $"{(_isDoingCleanUp ? "取消" : "处理")}中...({Progress:F2}%)";

        public async Task Loaded()
        {
            while (true)
            {
                await Task.Delay(100, token)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                if (_isDoingCleanUp)
                {
                    NotifyOfPropertyChange(() => Title);
                    break;
                }
            }
        }

        public void CancelTask()
        {
            cancelAction.Invoke();
        }

        public override Task<bool> CanCloseAsync()
        {
            if (!AllowClose)
            {
                CancelTask();
            }

            return Task.FromResult(AllowClose);
        }

        public static async Task<T> RunAsync<T>(
            IWindowManager windowManager,
            Func<ProcessProgress, CancellationToken, T> processFunc)
        {
            using CancellationTokenSource cts = new();
            void OnCancel()
            {
                try
                {
                    cts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // ignore
                }
            }

            ProgressViewModel vm = new(OnCancel, cts.Token);
            // Progress<T> 在 UI 线程创建，回调自动切回 UI，进度直接写 VM
            Progress<(double progress, string text)> progress = new(i =>
            {
                vm.Progress = i.progress;
                vm.Message = i.text;
            });
            windowManager.ShowWindow(vm);
            try
            {
                return await Task.Run(() =>
                    processFunc(progress, cts.Token), cts.Token);
            }
            finally
            {
                vm.AllowClose = true;
                vm.RequestClose();
            }
        }
    }
}
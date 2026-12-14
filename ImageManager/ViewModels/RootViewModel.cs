using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HandyControl.Controls;
using HandyControl.Data;
using HandyControl.Themes;
using ImageManager.Data;
using ImageManager.Logging;
using ImageManager.Settings;
using ImageManager.Themes;
using ImageManager.Tools;
using ImageManager.Tools.Extension;
using ImageManager.Windows;
using StyletIoC;
using Application = System.Windows.Application;
using Clipboard = System.Windows.Clipboard;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using IContainer = StyletIoC.IContainer;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Label = ImageManager.Data.Model.Label;
using Screen = Stylet.Screen;
using Window = System.Windows.Window;

namespace ImageManager.ViewModels
{
    public class RootViewModel : Screen, IInjectionAware
    {
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_NCRBUTTONDOWN = 0x00A4;

        private readonly ImageContext _context;
        private readonly IWindowManager _windowManager;
        private readonly IContainer _container;

        [Inject]
        public UserSettingsData UserSettingData { get; set; }
        public bool ThemeConfigShow { get; set; } = false;
        public string SearchText { get; set; }
        public List<Label> SearchedLabels { get; set; }
        public MainPageViewModel MainPageViewModel { get; set; }
        public bool ShowLabelPopup { get; set; }
        public WindowState WindowState { get; set; }
        public bool IsHideWhenScreenShoot
        {
            get => UserSettingData.IsHideWhenScreenShoot;
            set => UserSettingData.IsHideWhenScreenShoot = value;
        }
        public bool IsClipboardContainsImage => Clipboard.ContainsImage();

        public RootViewModel(IWindowManager windowManager, IContainer container, ImageContext context)
        {
            _windowManager = windowManager;
            _container = container;
            MainPageViewModel = new(this, context);
            _context = context;
        }

        public void Loaded()
        {
            bool res = !HotKey.Regist((Window)View,
                HotKey.KeyModifiers.Ctrl | HotKey.KeyModifiers.Shift | HotKey.KeyModifiers.Alt,
                Key.X, ScreenShot);
            // 注册失败
            if (!res)
            {
                Growl.Error("注册截图热键失败");
            }

            // 检查更新
            CheckUpdateAsync();

            // 机器心跳
            ServerApi.StartHeartbeat();

            // 还原或清理贴片
            RestoreOrClearStickers();

            // 注册窗口消息钩子
            RegisterWndProcHook();
        }

        private void RegisterWndProcHook()
        {
            HwndSource source = HwndSource.FromHwnd(new WindowInteropHelper((Window)View).Handle);
            source?.AddHook((nint hwnd, int msg, nint wParam, nint lParam, ref bool handled) =>
            {
                // 点击非客户区（标题栏）时清除搜索栏焦点。
                // 不标记 handled，拖动、双击、系统菜单等仍交给系统处理。
                if (msg is WM_NCLBUTTONDOWN or WM_NCRBUTTONDOWN)
                {
                    ClearSearchBarFocus();
                }
                return 0;
            });
        }

        /// <summary>
        /// 启动时：勾选则还原上次打开的贴片并清理孤儿图片；未勾选则清空全部贴片配置与 STMP 图片。
        /// </summary>
        private void RestoreOrClearStickers()
        {
            string folder = UserSettingData.StickerFolderPath;
            if (!Directory.Exists(folder))
            {
                return;
            }

            if (UserSettingData.RestoreStickerOnStartup)
            {
                HashSet<string> validFiles = [];
                foreach (string? fileName in UserSettingData.Stickers.ToList())
                {
                    string imagePath = Path.Join(folder, fileName);
                    string statePath = Path.Join(folder, fileName + ".xml");
                    StickerStateData? state = SettingsBase.Load<StickerStateData>(statePath);
                    if (state != null && File.Exists(imagePath))
                    {
                        validFiles.Add(fileName);
                        validFiles.Add(fileName + ".xml");
                        _windowManager.ShowWindow(new StickerViewModel(state));
                    }
                    else
                    {
                        // 图片或状态缺失，剔除残留登记
                        UserSettingData.Stickers.Remove(fileName);
                    }
                }
                // 删除未被任何贴片引用的孤儿文件（图片与 xml）
                foreach (string file in Directory.GetFiles(folder))
                {
                    if (!validFiles.Contains(Path.GetFileName(file)))
                    {
                        try
                        {
                            File.Delete(file);
                        }
                        catch (Exception ex)
                        {
                            LoggerFactory.GetLogger(nameof(RootViewModel)).Error(ex);
                        }
                    }
                }
            }
            else
            {
                // 不还原：清空登记与全部 STMP 文件
                UserSettingData.Stickers.Clear();
                foreach (string file in Directory.GetFiles(folder))
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception ex)
                    {
                        LoggerFactory.GetLogger(nameof(RootViewModel)).Error(ex);
                    }
                }
            }
        }

        public void UpdateSearchedLabels()
        {
            IQueryable<Label> query = _context.Labels.AsQueryable();
            string? searchText = SearchText?.Trim();
            if (!string.IsNullOrEmpty(searchText))
            {
                query = query.Where(l => l.Name.Contains(searchText));
            }

            SearchedLabels = query.OrderByDescending(l => l.Num).ToList();
        }
        public void LabelClick(Label label)
        {
            if (!MainPageViewModel.FilterLabels.Contains(label))
            {
                MainPageViewModel.FilterLabels.Add(label);
            }

            SearchText = string.Empty;
        }
        public void SearchBarGotFocus()
        {
            UpdateSearchedLabels();
            ShowLabelPopup = true;
        }
        public void SearchBarLostFocus()
        {
            ShowLabelPopup = false;
        }
        public void SearchBarKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                // 取消搜索
                SearchText = string.Empty;
                ClearSearchBarFocus();
            }
        }
        public void SearchStarted(string searchText)
        {
            MainPageViewModel.RefreshPicture();
        }
        public void ShowThemeConfig()
        {
            // 每次打开面板都取一次最新的系统强调色
            RefreshSystemAccent();
            ThemeConfigShow = true;
        }

        /// <summary>
        /// 当前主题模式，写入即生效并存盘。
        /// </summary>
        public ThemeMode ThemeMode
        {
            get => UserSettingData.ThemeMode;
            set
            {
                if (UserSettingData.ThemeMode == value)
                {
                    return;
                }

                UserSettingData.ThemeMode = value;
                AppTheme.Apply(value, UserSettingData.AccentIndex);
                RefreshSystemAccent();
                UserSettingData.Flush();
            }
        }

        /// <summary>
        /// 跟随系统时强调色不可选，改由系统决定。
        /// </summary>
        public bool IsAccentSelectable => ThemeMode != ThemeMode.System;

        /// <summary>
        /// 系统提供的强调色，仅在跟随系统时展示。
        /// </summary>
        public Brush SystemAccentBrush { get; private set; } = Brushes.Transparent;

        private void RefreshSystemAccent()
        {
            Brush? brush = ThemeManager.Current.GetAccentColorFromSystem();
            if (brush != null)
            {
                Brush copy = brush.Clone();
                copy.Freeze();
                brush = copy;
            }
            SystemAccentBrush = brush ?? Brushes.Transparent;
        }

        /// <summary>
        /// 当前强调色序号，写入即生效并存盘。
        /// </summary>
        public int AccentIndex
        {
            get => UserSettingData.AccentIndex;
            set
            {
                if (UserSettingData.AccentIndex == value)
                {
                    return;
                }

                UserSettingData.AccentIndex = value;
                AppTheme.ApplyAccent(value);
                UserSettingData.Flush();
            }
        }

        public void ChangeTheme(ThemeMode mode)
        {
            ThemeMode = mode;
        }

        /// <summary>
        /// 切换强调色。参数来自 XAML 的字符串序号，这里自行解析。
        /// 跟随系统时强调色由系统决定，这里直接忽略。
        /// </summary>
        public void ChangeAccent(string index)
        {
            if (!IsAccentSelectable)
            {
                return;
            }

            if (int.TryParse(index, out int value))
            {
                AccentIndex = value;
            }
        }

        /// <summary>
        /// 恢复默认外观：跟随系统 + 默认强调色。
        /// </summary>
        public void ResetAppearance()
        {
            ThemeMode = ThemeMode.System;
            AccentIndex = 0;
        }
        private void ClearSearchBarFocus()
        {
            Keyboard.ClearFocus();
            FocusManager.SetFocusedElement(View, View);
        }
        public void WindowMouseDown(object sender, MouseButtonEventArgs e)
        {
            // 消除焦点
            ClearSearchBarFocus();
        }

        #region 菜单栏
        public void PictureMenuSubmenuOpened()
        {
            NotifyOfPropertyChange(() => IsClipboardContainsImage);
        }

        public async Task AddPicturesInnerAsync(List<string> dirFiles)
        {
            AddPictureProcessor.AddPictureProcessorResult? addPictureResult = await ProgressViewModel.RunAsync(_windowManager, (progress, cancellationToken) =>
            {
                using ImageContext context = _container.Get<ImageContext>();
                AddPictureProcessor addPictureProcessor = new(UserSettingData, context);
                return addPictureProcessor.Process(dirFiles, progress, cancellationToken);
            });
            if (addPictureResult == null)
            {
                return;
            }

            (List<Data.Model.Picture>? pictures, int notPictureNum, int errorNum, int archiveNum) = addPictureResult.Value;
            // 准备完成，等待用户选择需要添加的图片
            int samePictureNum = pictures.Count(p => p.SamePicture?.Count > 0);
            int similarPictureNum = pictures.Count(p => p.SimilarPictures?.Count > 0);
            string message = $"共扫描到{pictures.Count}张图片（来自{archiveNum}个图库文件），" +
                $"跳过{notPictureNum}个非图片文件和{errorNum}个处理失败的文件；" +
                $"其中重复{samePictureNum}张、相似{similarPictureNum}张。";
            AddImageViewModel addImageViewModel = new(pictures, message, AddPictureSuccess, _context);
            _container.BuildUpEx(addImageViewModel);
            _windowManager.ShowWindow(addImageViewModel);
            //var progressViewModel = new ProgressViewModel((progress, cancellationToken) =>
            //{
            //    using var context = _container.Get<ImageContext>();
            //    var addPictureProcessor = new AddPictureProcessor(UserSettingData, context);
            //    var addPictureResult = addPictureProcessor.Process(dirFiles, progress, cancellationToken);
            //    if (cancellationToken.IsCancellationRequested)
            //        return;
            //    var (pictures, notPictureNum, errorNum, archiveNum) = addPictureResult!.Value;
            //    // 准备完成，等待用户选择需要添加的图片
            //    var samePictureNum = pictures.Count(p => p.SamePicture?.Count > 0);
            //    var similarPictureNum = pictures.Count(p => p.SimilarPictures?.Count > 0);
            //    var message = $"共扫描到{pictures.Count}张图片（来自{archiveNum}个图库文件），" +
            //        $"跳过{notPictureNum}个非图片文件和{errorNum}个处理失败的文件；" +
            //        $"其中重复{samePictureNum}张、相似{similarPictureNum}张。";
            //    var addImageViewModel = new AddImageViewModel(pictures, message, AddPictureSuccess);
            //    _container.BuildUpEx(addImageViewModel);
            //    Execute.OnUIThread(() =>
            //    {
            //        _windowManager.ShowWindow(addImageViewModel);
            //    });
            //});
            //_container.BuildUpEx(progressViewModel);
            //_windowManager.ShowWindow(progressViewModel);
        }

        private void AddPictureSuccess(object? sender, int pictureNum)
        {
            GrowlInfo growlInfo = new()
            {
                ConfirmStr = "更新",
                CancelStr = "取消",
                Message = $"成功添加{pictureNum}张图片，是否确定立刻更新主界面？",
                ActionBeforeClose = isConfirmed =>
                {
                    if (isConfirmed)
                    {
                        MainPageViewModel.RefreshPicture();
                        Growl.Info("已更新主界面", "RootViewMessage");
                    }
                    return true;

                },
                Token = "RootViewMessage"
            };
            Growl.Ask(growlInfo);
        }

        /// <summary>
        /// 添加图片
        /// </summary>
        public void AddPictures()
        {
            OpenFileDialog dialog = new()
            {
                Multiselect = true
            };
            DialogResult res = dialog.ShowDialog();
            if (res != DialogResult.OK)
            {
                return;
            }
            // 扫描和准备文件
            AddPicturesInnerAsync([.. dialog.FileNames]);
        }

        public void DragOver(object sender, DragEventArgs e)
        {
            e.Effects = (e.Data.GetDataPresent(DataFormats.FileDrop) ||
                         e.Data.GetDataPresent(DataFormats.Bitmap) ||
                         e.Data.GetDataPresent("FileContents"))
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            e.Handled = true;
        }

        public void Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                e.Data.GetData(DataFormats.FileDrop) is string[] paths &&
                paths.Length > 0)
            {
                AddPicturesInnerAsync([.. paths]);
            }
            else if (e.Data.GetDataPresent(DataFormats.Bitmap) &&
                     e.Data.GetData(DataFormats.Bitmap) is BitmapSource bitmap)
            {
                string tempFile = Path.GetTempFileName();
                using (FileStream fileStream = new(tempFile, FileMode.Create))
                {
                    PngBitmapEncoder encoder = new();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    encoder.Save(fileStream);
                }
                AddPicturesInnerAsync([tempFile]);
            }
            else if (e.Data.GetDataPresent("FileContents"))
            {
                string[] tempFile = VirtualFileHelper.SaveVirtualFileToDisk(e.Data);
                if (tempFile.Length > 0)
                {
                    AddPicturesInnerAsync([.. tempFile]);
                }
            }
        }

        /// <summary>
        /// 添加文件夹
        /// </summary>
        public void AddFolders()
        {
            FolderBrowserDialog dialog = new();
            DialogResult result = dialog.ShowDialog();
            if (result == DialogResult.OK)
            {
                // 扫描和准备文件
                AddPicturesInnerAsync([dialog.SelectedPath]);
                //var addImageProgressViewModelWrap = new ProgressViewModelWrap_AddImage(
                //                       new List<string>() { dialog.SelectedPath }, AddPictureSuccess);
                //_container.BuildUpEx(addImageProgressViewModelWrap);
                //_windowManager.ShowWindow(addImageProgressViewModelWrap.ProgressViewModel);
            }
        }

        private static BitmapSource? GetImageFromClipboard()
        {
            if (!Clipboard.ContainsImage())
            {
                return null;
            }
            BitmapSource image = Clipboard.GetImage();
            return image ?? null;
        }

        public void AddClipboardImage()
        {
            BitmapSource? image = GetImageFromClipboard();
            if (image == null)
            {
                return;
            }
            // 保存到临时文件
            string tempFile = Path.GetTempFileName();
            using (FileStream fileStream = new(tempFile, FileMode.Create))
            {
                PngBitmapEncoder encoder = new();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(fileStream);
            }
            AddPicturesInnerAsync([tempFile]);
        }

        public void StickClipboardImage()
        {
            BitmapSource? image = GetImageFromClipboard();
            if (image == null)
            {
                return;
            }

            System.Drawing.Bitmap bitmap = ImageUtility.ImageSourceToBitmap(image);
            StickerViewModel stickerViewModel = new(bitmap);
            _windowManager.ShowWindow(stickerViewModel);
        }

        /// <summary>
        /// 导入数据库
        /// </summary>
        public void ImportData()
        {
            // 选择要导入的文件
            OpenFileDialog dialog = new()
            {
                Filter = "数据库文件|*" + PictureDataArchive.Extension,
                Multiselect = true,
            };
            DialogResult result = dialog.ShowDialog();
            if (result != DialogResult.OK)
            {
                return;
            }

            AddPicturesInnerAsync([.. dialog.FileNames]);
        }

        private async void ExportDataAsync(string dataFilePath)
        {
            bool ret = await ProgressViewModel.RunAsync(_windowManager, (progress, cancellationToken) =>
            {
                using ImageContext context = _container.Get<ImageContext>();
                PictureDataArchive pictureDataArchive = new(UserSettingData, context, dataFilePath);
                pictureDataArchive.Save(context.Pictures, progress, cancellationToken);
                return true;
            });
            if (!ret)
            {
                return;
            }

            GrowlInfo growlInfo = new()
            {
                ConfirmStr = "打开输出目录",
                CancelStr = "取消",
                Message = $"导出成功，是否立刻打开输出目录？",
                ActionBeforeClose = isConfirmed =>
                {
                    if (isConfirmed)
                    {
                        // 打开输出目录
                        System.Diagnostics.Process.Start("explorer.exe", "/select," + dataFilePath);
                    }
                    return true;

                },
                Token = "RootViewMessage"
            };
            Growl.Ask(growlInfo);
        }

        /// <summary>
        /// 导出数据库
        /// </summary>
        public void ExportData()
        {
            // 选择要导出到的文件夹和文件名
            SaveFileDialog dialog = new()
            {
                Filter = "数据库文件|*" + PictureDataArchive.Extension,
            };
            DialogResult result = dialog.ShowDialog();
            if (result != DialogResult.OK)
            {
                return;
            }
            ExportDataAsync(dialog.FileName);
        }

        /// <summary>
        /// 截图
        /// </summary>
        public void ScreenShot()
        {
            if (IsHideWhenScreenShoot)
            {
                WindowState preWindowState = WindowState;
                if (preWindowState != WindowState.Minimized)
                {
                    WindowState = WindowState.Minimized;
                    Execute.PostToUIThreadAsync(async () =>
                    {
                        await Task.Delay(500);
                        ScreenShotWindow.ShowScreenShotWindow(_windowManager);
                        await Task.Delay(300);
                        WindowState = preWindowState;
                    });
                }
                else
                {
                    ScreenShotWindow.ShowScreenShotWindow(_windowManager);
                }
            }
            else
            {
                ScreenShotWindow.ShowScreenShotWindow(_windowManager);
            }

        }
        public void CheckUpdate()
        {
            UpdateViewModel updateViewModel = new();
            _windowManager.ShowWindow(updateViewModel);
        }
        public void About()
        {
            AboutViewModel aboutViewModel = new();
            _windowManager.ShowWindow(aboutViewModel);
        }

        /// <summary>
        /// 打开设置窗口。
        /// </summary>
        public void OpenSettings()
        {
            SettingsViewModel settingsViewModel = new();
            _container.BuildUpEx(settingsViewModel);
            _windowManager.ShowWindow(settingsViewModel);
        }
        #endregion

        private async void CheckUpdateAsync()
        {
            UpdateViewModel updateViewModel = new();
            if (await updateViewModel.NeedUpdateAsync())
            {
                GrowlInfo growlInfo = new()
                {
                    ConfirmStr = "更新",
                    CancelStr = "取消",
                    Message = $"发现新版本{updateViewModel.LatestVersion}，是否更新？",
                    ActionBeforeClose = isConfirmed =>
                    {
                        if (isConfirmed)
                        {
                            _windowManager.ShowWindow(updateViewModel);
                        }

                        return true;

                    },
                    Token = "RootViewMessage"
                };
                Growl.Ask(growlInfo);
            }
        }

        public void ParametersInjected()
        {
            // 得手动调用
            _container.BuildUp(MainPageViewModel);
            MainPageViewModel.ParametersInjected();
            AppTheme.Apply(UserSettingData.ThemeMode, UserSettingData.AccentIndex);
            RefreshSystemAccent();
        }

        protected override void OnClose()
        {
            UserSettingData.Flush();
            Application.Current.Shutdown();
        }
    }
}

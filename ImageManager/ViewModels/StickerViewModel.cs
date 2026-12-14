using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FreeImageAPI;
using ImageManager.Logging;
using ImageManager.Settings;
using ImageManager.Tools;
using ImageManager.Tools.Helper;
using ImageManager.Views;
using Path = System.IO.Path;
using Point = System.Windows.Point;
using Window = HandyControl.Controls.Window;

namespace ImageManager.ViewModels
{
    public class StickerViewModelWrapper(StickerViewModel sticker) : ICommand
    {
        public BitmapImage ThumbnailSource => sticker.ThumbnailSource;

        bool ICommand.CanExecute(object? parameter)
        {
            return true;
        }

        void ICommand.Execute(object? parameter)
        {
            sticker.FocusAndExpand();
        }

        event EventHandler? ICommand.CanExecuteChanged { add { } remove { } }
    }

    public class StickerViewModel : Screen
    {
        private readonly Logger _logger = LoggerFactory.GetLogger(nameof(StickerViewModel));
        private readonly Bitmap _sourceBitmap;
        private readonly BitmapImage _originalImageSource;
        private readonly StickerViewModelWrapper _wrapper;
        private readonly Point? _initPoint;
        private readonly bool _isRestore;
        private readonly bool _canZoomInInitially; // 是否允许初始缩放（来自剪贴板和图库文件时允许）

        public static ObservableCollection<StickerViewModelWrapper> Instances { get; } = [];

        public ImageSource ImageSource { get; private set; }
        public BitmapImage ThumbnailSource { get; private set; }

        /// <summary>
        /// 贴片持久化状态
        /// </summary>
        public StickerStateData StickerState { get; }

        /// <summary>
        /// 来自截图/剪贴板时才可加入图库
        /// </summary>
        public bool CanAddToDatabase => !StickerState.IsFromDatabase;

        // 来自图库文件：复制原文件保留格式
        public StickerViewModel(string imagePath) : this(LoadBitmapFromFile(imagePath),
                  new StickerStateData(SaveImageFromFile(imagePath), true), null, false, true)
        { }
        // 来自剪贴板
        public StickerViewModel(Bitmap bitmap)
            : this(bitmap, new StickerStateData(SaveImageFromBitmap(bitmap), false), null, false, true)
        { }
        // 来自截图
        public StickerViewModel(Bitmap bitmap, Point initPoint)
            : this(bitmap, new StickerStateData(SaveImageFromBitmap(bitmap), false), initPoint, false, false)
        { }
        // 启动还原：从 STMP 已有文件加载，不再复制
        public StickerViewModel(StickerStateData state)
            : this(LoadBitmapFromFile(Path.Join(UserSettingsData.Default.StickerFolderPath, state.ImageFileName)),
                   state, null, true, false)
        { }

        private StickerViewModel(Bitmap bitmap, StickerStateData state, Point? initPoint, bool isRestore, bool canZoomInInitially)
        {
            _sourceBitmap = bitmap;
            StickerState = state;
            _initPoint = initPoint;
            _isRestore = isRestore;
            _canZoomInInitially = canZoomInInitially;
            _originalImageSource = ImageUtility.BitmapToBitmapImage(bitmap);
            ImageSource = _originalImageSource;

            using Bitmap thumb = ImageUtility.Resize(bitmap, 175);
            ThumbnailSource = ImageUtility.BitmapToBitmapImage(thumb);

            _wrapper = new StickerViewModelWrapper(this);
            Instances.Add(_wrapper);

            if (!isRestore)
            {
                RegisterNewSticker();
            }
        }

        private static Bitmap LoadBitmapFromFile(string imagePath)
        {
            using FreeImageBitmap fib = FreeImageBitmap.FromFile(imagePath);
            return fib.ToBitmap();
        }

        // 把图库原文件复制到 STMP，保留原格式，返回 STMP 内文件名
        private static string SaveImageFromFile(string imagePath)
        {
            string fileName = Guid.NewGuid().ToString("N") + Path.GetExtension(imagePath);
            string targetPath = Path.Join(UserSettingsData.Default.StickerFolderPath, fileName);
            File.Copy(imagePath, targetPath);
            return fileName;
        }

        // 把内存位图以 PNG 写入 STMP，返回 STMP 内文件名
        private static string SaveImageFromBitmap(Bitmap bitmap)
        {
            string fileName = Guid.NewGuid().ToString("N") + ".png";
            bitmap.Save(Path.Join(UserSettingsData.Default.StickerFolderPath, fileName), ImageFormat.Png);
            return fileName;
        }

        private string ImageFilePath => Path.Join(UserSettingsData.Default.StickerFolderPath, StickerState.ImageFileName);

        // ── 状态持久化 ───────────────────────────────────────────────────────

        // 新建贴片
        private void RegisterNewSticker()
        {
            UserSettingsData.Default.Stickers.Add(StickerState.ImageFileName);
        }

        // ── View 生命周期 ────────────────────────────────────────────────────

        protected override void OnViewLoaded()
        {

            // 还原时，若上次折叠，则按上次裁剪区域生成局部小图
            if (_isRestore)
            {
                if (StickerState.IsFolded)
                {
                    int cropW = Math.Min(_sourceBitmap.Width, (int)(64 / StickerState.ZoomRate));
                    int cropH = Math.Min(_sourceBitmap.Height, (int)(64 / StickerState.ZoomRate));
                    CroppedBitmap croppedBitmap = new(_originalImageSource, new Int32Rect(StickerState.FoldCropX, StickerState.FoldCropY, cropW, cropH));
                    ImageSource = croppedBitmap;
                }
            }

            if (_initPoint != null)
            {
                // 只有在这个时候，设置 Left/Top ，才会同时被DPI转换。
                StickerState.Top = _initPoint.Value.Y;
                StickerState.Left = _initPoint.Value.X;
            }

            // 初始缩放：如果图片尺寸大于屏幕尺寸的 90%，则按比例缩小到屏幕内
            if (_canZoomInInitially)
            {
                StickerView view = (StickerView)View;
                _ = view.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                {
                    double actualHeight = view.StickerImage.ActualHeight;
                    double actualWidth = view.StickerImage.ActualWidth;
                    WindowInteropHelper interopHelper = new(view);
                    System.Windows.Forms.Screen screen = System.Windows.Forms.Screen.FromHandle(interopHelper.Handle);
                    int screenWidth = screen.WorkingArea.Width;
                    int screenHeight = screen.WorkingArea.Height;
                    DpiScale dpiInfo = VisualTreeHelper.GetDpi(view);
                    double scaleX = dpiInfo.DpiScaleX;
                    double scaleY = dpiInfo.DpiScaleY;
                    double wpfWidth = screenWidth / scaleX;
                    double wpfHeight = screenHeight / scaleY;
                    if (actualWidth > wpfWidth * 0.9 || actualHeight > wpfHeight * 0.9)
                    {
                        // Adjust the size or position if needed
                        double widthRatio = wpfWidth / actualWidth;
                        double heightRatio = wpfHeight / actualHeight;
                        double zoomFactor = Math.Min(widthRatio, heightRatio) * 0.9; // Slightly smaller than the screen
                        StickerState.ZoomRate = zoomFactor;
                    }
                });
            }
        }

        protected override void OnClose()
        {
            StickerState.Flush();
            _sourceBitmap.Dispose();
        }

        // ── {s:Action} 命令与事件方法 ────────────────────────────────────────

        public void CloseWindow()
        {
            // 用户主动关闭单张贴片：移出清单
            _ = UserSettingsData.Default.Stickers.Remove(StickerState.ImageFileName);
            RequestClose();
        }

        public void CopyImage()
        {
            if (StickerState.IsFolded)
            {
                return;
            }
            //Clipboard.SetImage(ImageUtility.BitmapToBitmapImage(_sourceBitmap));

            try
            {
                ImageClipboardHelper.SetImage(_sourceBitmap);
            }
            catch (ExternalException ex)
            {
                _logger.Error($"{ex.Message}，剪贴板占用者：{ImageClipboardHelper.GetClipboardOpener()}");
                _ = MessageBox.Show($"复制图片到剪贴板失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (StickerState.IsFolded)
            {
                return;
            }

            ModifierKeys modifiers = Keyboard.Modifiers;
            if (modifiers.HasFlag(ModifierKeys.Control))
            {
                OpacityInner(StickerState.WindowOpacity + (e.Delta / 2000.0));
            }
            else if (modifiers.HasFlag(ModifierKeys.Shift))
            {
                RotationInner(StickerState.RotationAngle + (e.Delta / 120.0));
            }
            else
            {
                ZoomInner(StickerState.ZoomRate + (e.Delta / 5000.0));
            }
        }

        public void MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (StickerState.IsFolded)
            {
                Expand();
            }
            else
            {
                Fold(e);
            }
        }

        public void IncreaseZoom(string zoomRate)
        { if (StickerState.IsFolded) { return; } ZoomInner(StickerState.ZoomRate + double.Parse(zoomRate)); }
        public void ZoomTo(string zoomRate)
        { if (StickerState.IsFolded) { return; } ZoomInner(double.Parse(zoomRate)); }

        public void IncreaseRotate(string rotationStr)
        { if (StickerState.IsFolded) { return; } RotationInner(StickerState.RotationAngle + double.Parse(rotationStr)); }
        public void ResetRotation()
        { if (StickerState.IsFolded) { return; } RotationInner(0); }

        public void HorizontalFlip()
        { if (StickerState.IsFolded) { return; } StickerState.IsFlippedH = !StickerState.IsFlippedH; }
        public void VerticalFlip()
        { if (StickerState.IsFolded) { return; } StickerState.IsFlippedV = !StickerState.IsFlippedV; }

        public void IncreaseOpacity(string opacityStr)
        { if (StickerState.IsFolded) { return; } OpacityInner(StickerState.WindowOpacity + double.Parse(opacityStr)); }
        public void SetOpacity(string opacityStr)
        { if (StickerState.IsFolded) { return; } OpacityInner(double.Parse(opacityStr)); }

        public void AddToDatabase()
        {
            if (StickerState.IsFolded)
            {
                return;
            }
            // 图片已落盘到 STMP，直接复用，无需再写临时文件
            RootViewModel? rootViewModel = (Application.Current.MainWindow as Window)?.DataContext as RootViewModel;
            _ = (rootViewModel?.AddPicturesInnerAsync([ImageFilePath]));
        }

        public void FocusAndExpand()
        {
            if (StickerState.IsFolded)
            {
                Expand();
            }

            StickerView view = (StickerView)View;
            _ = view.Activate();
        }

        // ── 内部辅助 ────────────────────────────────

        private void ZoomInner(double rate)
        {
            int minRate = 40 / Math.Min(_sourceBitmap.Width, _sourceBitmap.Height);
            StickerState.ZoomRate = Math.Max(rate, minRate);
        }

        private void OpacityInner(double opacity)
        {
            StickerState.WindowOpacity = Math.Clamp(opacity, 0.05, 1.0);
        }

        private void RotationInner(double angle)
        {
            StickerState.RotationAngle = angle % 360;
        }

        // ── 折叠/展开 ────────────────────────────────────────────────────────

        private void Fold(MouseButtonEventArgs e)
        {
            // view
            StickerView view = (StickerView)View;

            Point clickInImage = e.GetPosition(view.StickerImage);
            // 转换为像素坐标
            int pixelX = (int)(clickInImage.X / view.StickerImage.ActualWidth * _sourceBitmap.Width);
            int pixelY = (int)(clickInImage.Y / view.StickerImage.ActualHeight * _sourceBitmap.Height);
            int cropW = Math.Min(_sourceBitmap.Width, (int)(64 / StickerState.ZoomRate));
            int cropH = Math.Min(_sourceBitmap.Height, (int)(64 / StickerState.ZoomRate));
            pixelX = Math.Clamp(pixelX - (cropW / 2), 0, _sourceBitmap.Width - cropW);
            pixelY = Math.Clamp(pixelY - (cropH / 2), 0, _sourceBitmap.Height - cropH);
            StickerState.FoldCropX = pixelX;
            StickerState.FoldCropY = pixelY;
            CroppedBitmap croppedBitmap = new(_originalImageSource, new Int32Rect(pixelX, pixelY, cropW, cropH));
            ImageSource = croppedBitmap;

            // 计算折叠后窗口的边界框尺寸，考虑旋转角度
            double rad = StickerState.RotationAngle * Math.PI / 180.0;
            double cosA = Math.Abs(Math.Cos(rad));
            double sinA = Math.Abs(Math.Sin(rad));
            double bbW = (croppedBitmap.Width * cosA) + (croppedBitmap.Height * sinA);
            double bbH = (croppedBitmap.Width * sinA) + (croppedBitmap.Height * cosA);
            bbW = (bbW * StickerState.ZoomRate) + 4; //px 边框为 2px，四周共 4px
            bbH = (bbH * StickerState.ZoomRate) + 4; //px

            // 计算折叠后窗口位置偏移量，使点击点位于折叠后窗口中心
            Point clickInWindow = e.GetPosition(view);
            StickerState.FoldOffsetX = clickInWindow.X - (bbW / 2);
            StickerState.FoldOffsetY = clickInWindow.Y - (bbH / 2);
            double newLeft = StickerState.Left + StickerState.FoldOffsetX;
            double newTop = StickerState.Top + StickerState.FoldOffsetY;
            _ = view.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                StickerState.Left = newLeft;
                StickerState.Top = newTop;
                StickerState.IsFolded = true;
            });
        }

        private void Expand()
        {
            StickerView view = (StickerView)View;
            _ = view.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                ImageSource = _originalImageSource;
                StickerState.IsFolded = false;

                StickerState.Left -= StickerState.FoldOffsetX;
                StickerState.Top -= StickerState.FoldOffsetY;
            });
        }
    }
}
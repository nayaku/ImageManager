using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using ImageManager.Themes;
using ImageManager.Tools;

namespace ImageManager.Settings
{
    public class UserSettingsData : SettingsBase
    {
        private const string SettingsDataFile = "UserSettings.xml";

        public override string FilePath => SettingsDataFile;

        /// <summary>
        /// 存储路径
        /// </summary>
        [SettingsItem("存储路径",
            "图片存放位置。修改后会把已有图片复制到新目录并重启程序。",
            AlertMessage = "此操作会将全部文件复制到新目录，完成后程序自动重启。\n" +
            "原目录文件保留，需自行清理。\n" +
            "复制过程无法操作程序！\n\n" +
            "是否继续？",
            Group = "存储",
            OnValueChange = nameof(OnStorePathChange), NeedRestart = true)]
        [FilePath(SettingsPathKind.Folder, ErrorMessage = "存储路径无效")]
        public string StorePath { get; set; } = "SD";

        public string ImageFolderPath => Path.Join(StorePath, "IMG");
        public string TempFolderPath => Path.Join(StorePath, "TMP");
        /// <summary>
        /// 贴片存储路径
        /// </summary>
        public string StickerFolderPath => Path.Join(StorePath, "STMP");

        /// <summary>
        /// 启动时还原贴片
        /// </summary>
        [SettingsItem("启动时还原贴片",
            "退出程序时仍打开的贴片，下次启动时自动恢复原位置和状态。",
            Group = "行为")]
        public bool RestoreStickerOnStartup { get; set; } = true;

        /// <summary>
        /// 启动时清理空标签
        /// </summary>
        [SettingsItem("启动时清理空标签",
            "每次启动时自动删除没有任何图片的标签，避免标签过多导致查找困难。",
            Group = "行为")]
        public bool ClearUnUsedLabel { get; set; } = true;

        /// <summary>
        /// 截图时隐藏主窗口
        /// </summary>
        [SettingsItem("截图时隐藏主窗口",
            "截图前自动最小化主窗口，避免主窗口被截进画面，截图开始后恢复。",
            Group = "行为")]
        public bool IsHideWhenScreenShoot { get; set; } = true;

        /// <summary>
        /// 缩略图最大宽度
        /// </summary>
        [SettingsItem("缩略图最大宽度",
            "导入图片时，宽度超过此值的图片会等比缩小到该宽度作为缩略图，用于图库预览；修改后仅对新导入的图片生效",
            Group = "图片", Unit = "px")]
        [Range(100, 2000, ErrorMessage = "缩略图宽度必须在 100 到 2000 之间")]
        public int ThumbnailWidth { get; set; } = 600;

        /// <summary>
        /// 检测相似图片
        /// </summary>
        [SettingsItem("检测相似图片",
            "添加图片时检查图库中是否已有相似的图片，有则标记为「相似」并默认不添加。完全相同的图片始终会被检测。",
            Group = "图片")]
        public bool EnableSimilarPictureCheck { get; set; } = true;

        /// <summary>
        /// 相似度阈值
        /// </summary>
        [SettingsItem("相似度阈值",
            "数值越高，只有越接近的图片才会被判为相似；调低会标出更多相似图片。仅在开启「检测相似图片」时生效。",
            Group = "图片")]
        [Range(0.6, 1.0, MaximumIsExclusive = true, ErrorMessage = "图片相似度阈值必须在 0.6 到 1 之间")]
        public double SimilarityThreshold { get; set; } = 0.9;

        /// <summary>
        /// 每次加载图片数量
        /// </summary>
        public int TakePictureNumOneTime { get; set; } = 20;

        /// <summary>
        /// 第一次加载图片数量
        /// </summary>
        public int FirstLoadPictureNum { get; set; } = 50;

        /// <summary>
        /// 下次启动需要删除的图片
        /// </summary>
        public List<string>? WaitToDeleteFiles { get; set; }

        /// <summary>
        /// 已打开贴片
        /// </summary>
        public ObservableCollection<string> Stickers { get; set; } = [];

        /// <summary>
        /// 主题模式（明 / 暗 / 跟随系统）
        /// </summary>
        public ThemeMode ThemeMode { get; set; } = ThemeMode.System;
        /// <summary>
        /// 强调色序号，对应 Themes/Tokens.Common.xaml 中的 AppAccent0..5
        /// </summary>
        public int AccentIndex { get; set; } = 0;
        /// <summary>
        /// 卡片宽度
        /// </summary>
        public double CardWidth { get; set; } = 240;


        public OrderByEnum OrderBy { get; set; } = OrderByEnum.AddTime;
        public bool IsDesc { get; set; } = true;
        public bool IsGroup { get; set; } = false;

        private static UserSettingsData? _default = null;
        public static UserSettingsData Default
        {
            get
            {
                if (_default != null)
                {
                    return _default;
                }

                _default = Load<UserSettingsData>(SettingsDataFile) ?? new UserSettingsData();
                // 反序列化不会走构造函数，这里补上目录创建
                _default.EnsureDirectories();
                return _default;
            }
        }


        public UserSettingsData()
        {
            EnsureDirectories();
        }

        /// <summary>
        /// 创建 IMG / TMP / STMP 目录
        /// </summary>
        public void EnsureDirectories()
        {
            foreach (string? directory in new[]
                     {
                         ImageFolderPath, TempFolderPath, StickerFolderPath
                     })
            {
                _ = Directory.CreateDirectory(directory);
            }
        }

        public static bool OnStorePathChange(
            object oldValue, object newValue, SettingsBase settings, ProcessProgress progress,
            out string? errorMessage, CancellationToken cancellationToken = default)
        {
            return FolderMigrator.Copy((string)oldValue, (string)newValue, progress,
                out errorMessage, cancellationToken);
        }
    }

    public enum OrderByEnum { AddTime, Title, AddState }
}

# CLAUDE.md

本文件为 Claude Code (claude.ai/code) 在本仓库工作时提供指导说明。

## 项目概述

**素材管理姬 (ImageManager)** — 一款面向画师的 WPF 桌面图片素材管理工具。核心功能：基于标签的分类管理、感知哈希去重、截图捕获、多格式图片支持。

- 框架：.NET 8，TFM `net8.0-windows7.0`（WPF）
- UI：HandyControls（Material Design）、XAML
- MVVM：Stylet 1.3.7（IoC 容器 + MVVM 框架）
- `INotifyPropertyChanged` 通过 **PropertyChanged.Fody**（编译期 IL 织入）实现，ViewModel 中无需手动调用 `OnPropertyChanged`

## 构建与运行

```powershell
# 构建项目
dotnet build ImageManager/ImageManager.csproj

# 构建整个解决方案
dotnet build ImageManager.sln

# 运行
dotnet run --project ImageManager/ImageManager.csproj

# 发布（Release）
dotnet publish ImageManager/ImageManager.csproj -c Release
```

> 构建前需先关闭正在运行的 `ImageManager.exe`，否则输出被占用（`MSB3027`）。

`Properties\DesignTimeResources.xaml` 已由 SDK 默认通配包含为 `Page`，csproj 只用 `<Page Update>` 补设计器元数据
（`Generator` / `SubType` / `ContainsDesignTimeResources`），因此 `dotnet build ImageManager.sln` 与
`dotnet build ImageManager/ImageManager.csproj` 都能直接构建。
**不要改回 `<Page Include>`**：解决方案上下文下会与默认通配重复，报 `NETSDK1022`。

项目没有自动化测试，测试均为运行应用后手动验证。

## 架构

### Stylet MVVM

- **Bootstrapper.cs** — IoC 注册、启动时执行 EF Core 迁移
- **ViewModels/** — 全部业务逻辑；Stylet 按命名约定将 VM 与 View 绑定（`FooViewModel` ↔ `FooView`）
- **Views/** — 以 XAML 为主，通过 `{Binding}` 绑定 VM；只有 `MainPageView.xaml.cs`（框选）与 `ProgressView.xaml.cs`（进度文字排版）等少数视图带后台代码
- **Controls/** — 自定义控件与附加属性：`ScrollViewerMonitor`（滚动到底部时自动触发懒加载命令，支撑下方"滚动追加"）、`Canvas`、`CornerClip`（圆角裁剪：`Radius` 裁四角，`TopRadius` 只裁上面两角——`Border` 自身不会裁子元素）
- **Windows/** — 独立浮窗（`ScreenShotWindow`），运行于主 Shell 之外
- **Logging/** — 轻量自定义日志 `Logger` / `LoggerFactory`，以及崩溃上报 `Report`，详见下方"日志与崩溃上报"

`RootViewModel : Screen` 直接持有 `MainPageViewModel`，`RootView.xaml` 用 `<ContentControl s:View.Model="{Binding MainPageViewModel}" />`
承载主页；项目未使用 Stylet 的 `IConductor` / `INavigationController`。

### 贴纸（Sticker）

将图片以无边框置顶浮窗"贴"在桌面，供画师参考。入口：主页双击/右键打开图片，或向主窗口拖入图片。
实现是标准 MVVM：`StickerViewModel : Screen` + `StickerView`，由 `WindowManager.ShowWindow(vm)` 弹出。

- **StickerViewModel.cs** — 单张贴纸的全部逻辑：缩放、旋转、水平/垂直翻转、窗口透明度（均可用滚轮 + 修饰键调节：Ctrl=透明度、Shift=旋转、无=缩放）
- **视图变换全部下沉到绑定**：VM 不持有 `DisplayWidth` 之类的派生属性，也不手算 DPI；
  `StickerView.xaml` 中 `Image` 用 `Stretch="None"`，翻转/缩放/旋转/透明度一律绑定 `StickerState` 上的计算属性
  （`FlipScaleX`、`FlipScaleY`、`EffectiveOpacity`），DPI 交由 WPF 处理
- 双击**折叠（Fold）**：将贴纸收缩为点击位置的局部小图，再次双击展开。
  裁剪用 WPF `CroppedBitmap` 直接切源位图，边长为 `64 / ZoomRate` 源像素——
  即折叠后屏幕尺寸恒为 64×64，与当前缩放无关。折叠时按旋转角算包围盒，反推 `FoldOffsetX/Y` 让点击点落在新窗口中心
- **初始缩放**：图库/剪贴板来源的贴片在 `DispatcherPriority.Loaded` 后测量 `ActualWidth/Height`，
  若超出所在屏幕工作区（换算为 DIP 后）的 90%，则按较小比例把 `ZoomRate` 压到屏幕内（再乘 0.9 留边）；
  截图（已指定 `initPoint`）与启动还原不参与，由 `_canZoomInInitially` 控制
- `Instances` 静态集合保存所有贴片包装（`StickerViewModelWrapper`，暴露 `ThumbnailSource`）；贴纸右键菜单「参考图列表」据此列出全部贴片，点击即 `FocusAndExpand()`
- **落盘**：创建贴片时图片即写入 `StorePath\STMP`（默认 `SD\STMP`；图库来源用 `File.Copy` 保留原格式，截图/剪贴板编码为 PNG，文件名为 GUID）。`AddToDatabase()` 直接复用该 STMP 文件回存图库
- **状态持久化**：每张贴片一个独立的 `STMP\{GUID}.xml`，由 `StickerStateData`（继承 `SettingsBase`）自行防抖存盘——
  任意属性变更即触发，无轮询、无状态比对。窗口坐标由 XAML 双向绑定（`Left/Top` `Mode=TwoWay`）直接写入 state。
  `UserSettingsData.Stickers` 仅是一份 `ObservableCollection<string>` 文件名登记表，不含状态数据。
  状态只保存 DPI 无关量（缩放因子、源像素裁剪、DIP 坐标）
- **启动还原**：在设置窗口开启「启动时还原贴片」（`RestoreStickerOnStartup`）后，`RootViewModel.RestoreOrClearStickers()`
  遍历登记表逐个 `SettingsBase.Load<StickerStateData>` 重建贴片，剔除图片或 xml 缺失的残留登记，并删除未被引用的 STMP 孤儿文件；
  未开启则清空登记表与 STMP 全部文件。关闭单张贴片只移出登记表，其 STMP 文件留待下次启动作为孤儿清理
- 四种构造：`StickerViewModel(string imagePath)`（来自图库文件，`IsFromDatabase=true`，允许初始缩放）/ `StickerViewModel(Bitmap)`（剪贴板，允许初始缩放）/ `StickerViewModel(Bitmap, Point)`（截图，落点为 `initPoint`，不做初始缩放）/ `StickerViewModel(StickerStateData)`（启动还原，从 STMP 已有文件加载、不复制）

### 拖拽导入

主窗口（`RootViewModel.DragOver` / `Drop`）支持三类拖入：

- `FileDrop` — 本地文件路径
- `Bitmap` — 内存位图（如从其他程序拖出的图像）
- `FileContents` — **虚拟文件**（浏览器、压缩包等直接拖出、磁盘上尚不存在的文件），由 `Tools/VirtualFileHelper.cs` 通过 COM `IDataObject`（FileGroupDescriptorW / FileContents）读取并落盘到临时目录后导入

### 数据层

- **ImageContext.cs** — EF Core `DbContext`，使用 SQLite（连接串 `Data Source=Image.db`，相对当前工作目录）；通过 EF 代理实现懒加载
- **Data/Model/** — `Picture`（图片记录，含 MD5 和感知哈希）、`Label`（标签），多对多关系
- **PictureFactory.cs** — 单张图片处理：格式识别、MD5 哈希、感知哈希（Shipwreck.Phash）、缩略图生成
- **AddPictureProcessor.cs** — 批量添加：收集拖入/选中的文件与目录下的文件，逐个交给 `PictureFactory`，
  遇到 `.pdaf` 则调 `PictureDataArchive.Load`；返回 `AddPictureProcessorResult`（图片列表与非图片 / 出错 / 归档计数）
- **PictureDataArchive.cs** — 自定义图库归档格式 `.pdaf`（Magic `PDAF`）：`Save` / `Load` 实现整库的导出/导入，
  进度通过 `ProcessProgress` 参数汇报（见下方"进度窗口"）
- **Migrations/** — EF Core 代码优先迁移；新建 Schema 变更需执行 `dotnet ef migrations add <Name>`。`MigrationCustom.cs` / `MigratorEx.cs` 为自定义迁移逻辑（标准 EF 迁移之外的数据/结构修补）

### 配置持久化

配置类全部位于 `Settings/`（命名空间 `ImageManager.Settings`），持久化为 XML 文件（非 SQLite）：

| 类 | 文件 | 内容 |
|---|---|---|
| `UserSettingsData` | `UserSettings.xml` | **全部**持久化配置都在这一个类里：<br>• 设置界面可见项（标了 `[SettingsItem]`）：`StorePath`、`RestoreStickerOnStartup`、`ClearUnUsedLabel`、`IsHideWhenScreenShoot`、`ThumbnailWidth`、`EnableSimilarPictureCheck`、`SimilarityThreshold`<br>• 界面状态：`ThemeMode`（默认跟随系统）、`AccentIndex`、`CardWidth`、`OrderBy`（`OrderByEnum`）、`IsDesc`、`IsGroup`<br>• 内部参数：`FirstLoadPictureNum`、`TakePictureNumOneTime`<br>• 运行状态：`WaitToDeleteFiles`、`Stickers`（贴片文件名登记表）<br>派生只读路径 `ImageFolderPath` / `TempFolderPath` / `StickerFolderPath`（`StorePath` 下的 IMG / TMP / STMP），构造/加载后 `EnsureDirectories()` 自动创建 |
| `StickerStateData` | `STMP\{GUID}.xml` | 单张贴片状态，详见"贴纸（Sticker）" |
| `TempStateData` | 不落盘 | 进程内临时状态（`IsMigrating`），继承 `PropertyChangedBase` 而非 `SettingsBase` |

`UserSettingsData` 与 `TempStateData` 各有 `static Default` 单例，在 `Bootstrapper` 中以 `ToInstance` 注册进 IoC，VM 通过 `[Inject]` 获取。
新增配置项直接加到 `UserSettingsData`；需要出现在设置界面就标 `[SettingsItem]`，否则只是普通属性。

`SettingsBase.cs` 是可持久化配置类的基类。新增配置类照此约定即可自动获得存盘能力：

- 继承 `SettingsBase : PropertyChangedBase`，重写 `abstract string FilePath`（只读属性不会被序列化；若可写则须标 `[XmlIgnore]`），并提供 `static Default => Load<T>(...) ?? new T()` 单例
- **自动防抖存盘**：`OnPropertyChanged` 触发 800ms 单次 `Timer`，期间的连续变更合并为一次写盘。
  由 PropertyChanged.Fody 织入，故普通自动属性赋值即会触发——无需手写存盘调用
- `Flush()` — 停掉定时器并立即写盘（如 `RootViewModel.OnClose`、主题/强调色切换后）
- `AutoSave = false` — 临时实例可关闭自动存盘
- `static Load<T>(filePath)` — 反序列化；文件不存在或解析失败返回 `null`（异常已记入日志），调用方须处理 null
- `Save()` 内部加锁并自动创建目录
- **路径基准**：`UserSettings.xml`、`Image.db`、默认 `StorePath`（`SD`）都是相对路径，按**当前工作目录**解析，
  并不会自动拼 `AppPaths.RootDir`；正常启动与 `App.RestartApplication()`（显式设 `WorkingDirectory`）时即软件目录。
  日志/崩溃包在 `%LocalAppData%`

### 设置界面（SettingsView）

- 入口：主界面菜单栏「帮助」右侧的「设置」；`RootViewModel.OpenSettings()` 用 `ShowWindow` 打开（非模态）。
- **反射生成**：`SettingsViewModel.GenerateItems()` 反射 `UserSettingsData` 中标了 `[SettingsItem]` 的公共属性，
  按 `Order`、声明顺序排序后按 `Group` 分组（无分组归入「常规」），每项一个 `SettingsItemViewModel`
- **`[SettingsItem(displayName, description)]`**（`SettingsAttribute.cs`）的可选参数：
  - `Group` / `Order` / `Unit`：分组、排序、单位
  - `Editor`：编辑器，`Auto` 时按类型推断（bool→`Toggle`，数值→`Number`，枚举→`Choice`，带 `[FilePath]` 的 string→`Folder`/`File`，其余→`Text`）
  - `AlertMessage` / `NoticeTitle`：修改前弹确认框，取消则不改
  - `OnValueChange`：值变更前调用的**静态方法名**，签名须符合 `OnValueChangeFunc`；返回 `false` 则拒绝修改并弹出 `errorMessage`
  - `NeedRestart`：修改成功后提示并调用 `App.RestartApplication()`
- 校验：数值用 `[Range]`（同时决定滑块范围与范围提示），路径用 `[FilePath(SettingsPathKind.Folder)]`（或 `File`）
  （`FilePathAttribute.cs`：非空、无非法字符、类型匹配、目录可创建），错误显示在行内 `ErrorMessage`
- `SettingsView.xaml` 目前只有 `Toggle`（`ToggleButtonSwitch`）、`Number`（滑块 + 数字框）、`Folder`（路径框 + 更改 + 打开）、
  `Text` 四种模板；`File` / `Choice` 会退回 `Text` 模板，用到时需补模板。文本框用 `TextBoxHelper.UpdateOnEnter` 回车提交
- 写值流程（`SettingsItemViewModel.UpdateValue`）：校验 → 路径经 `AppPaths.ResolvePath` 转换（软件目录内存相对路径）→
  `AlertMessage` 确认 → `OnValueChange`（在进度窗口中执行）→ 写属性并 `Flush()` → `NeedRestart` 则重启
- **改 StorePath**：`OnStorePathChange` → `Tools/FolderMigrator.Copy` 把旧 `StorePath` 整个目录递归复制到新目录，成功后重启；原目录文件保留。
  拒绝的情况：新旧相同、新目录在旧目录内部、目标目录非空、目标不可写、磁盘空间不足（按簇大小估算并预留 50MB）

### 进度窗口（ProgressViewModel）

耗时操作统一用 `ProgressViewModel.RunAsync(windowManager, (progress, token) => ...)`：弹出进度窗口，
在 `Task.Run` 中执行委托并返回其结果，结束后自动关闭窗口；用户关窗即触发取消（`CancellationToken`）。

- 进度类型是 `ProcessProgress.cs` 中的全局别名：`ProcessProgress = IProgress<(double progress, string text)>`，
  `progress` 取 0–100；`Progress<T>` 在 UI 线程创建，回调自动切回 UI
- 现有调用方：添加图片（`AddPictureProcessor`）、导出图库（`PictureDataArchive.Save`）、设置项 `OnValueChange`（如存储路径迁移）

### 日志与崩溃上报

- **目录**：`Tools/AppPaths.cs` 统一定义；日志与崩溃包在 `%LocalAppData%\ImageManager` 下，
  日志在 `Logs\`，崩溃包在 `Crashes\`
- **日志**：`Logger.Log` 写 Info 及以上等级，文件名为 `{PID}_{yyyy-MM-dd}.log`（按进程、按天），
  多线程写入由静态锁保护；`Logger.GetLogPath(date)` 供打包时定位日志文件
- **崩溃上报**（仅 Release）：`Log(..., report: true)` 触发 `Report.ReportCrash`，
  打包 `crash.txt`（版本、OS、运行时、内存、异常）和当前进程最近 3 天的日志为 zip，
  以 multipart 上传至 `ReportUrl`，zip 无论成败均保留在 `Crashes\`；同一崩溃 10 分钟内只报一次
- **同步/异步**：默认在线程池后台上报，不阻塞 UI；进程即将退出的场景（启动失败、
  `AppDomain.UnhandledException`）须传 `waitReport: true` 同步等待，否则后台任务会被杀掉
- `Report` 内部不抛异常，所有 Growl 通知经 `Notify` 切回 UI 线程
- **机器信息**：`Tools/Machine.cs` 通过 WMI（`System.Management`）获取 CPU/主板/系统盘序列号与 OS 名称；
  `GetMachineCode()` 为三者拼接后的 MD5，随崩溃包上报。启动时会把这些信息写入日志
- 版本号统一用 `App.AppVersion`

### 机器心跳与在线人数

- `Tools/ServerApi.cs` 集中服务端访问，`BaseUrl` 为唯一的服务端地址（`Report` 的上报地址也由它拼接）
- **心跳**：`RootViewModel.Loaded` 调用 `ServerApi.StartHeartbeat()`，启动即 POST `machines/`，
  之后每 20 分钟一次（须小于服务端 1 小时会话窗口）；Debug/Release 均运行，失败只记 Warn 日志、不弹通知
- **在线人数**：`GetOnlineCountAsync()` 请求 `machines/current`，失败返回 `null`；仅在「关于」窗口显示

### 关键工具类（`Tools/`）

| 文件 | 用途 |
|---|---|
| `AppPaths.cs` | 软件目录 `RootDir`、LocalAppData 日志/崩溃包路径；`ResolvePath()` 把软件目录内的路径转成相对路径 |
| `FolderMigrator.cs` | 存储路径迁移：校验目标、估算磁盘空间、带进度递归复制 |
| `ReadableSizeTool.cs` | 字节数转可读大小（KB / MB / GB） |
| `StringArrayExtensions.cs` | `string[].StartsWith(prefix)`，按路径段判断目录包含关系 |
| `Machine.cs` | WMI 读取硬件序列号、OS 名称，生成机器码 |
| `ServerApi.cs` | 服务端地址、机器心跳、在线人数查询 |
| `HotKey.cs` | 全局 Win32 热键注册（截图：Ctrl+Shift+Alt+X） |
| `DisplayAPI.cs` | 多显示器检测与 DPI 处理 |
| `ImageUtility.cs` | 使用 FreeImage 加载/缩放图片 |
| `VirtualFileHelper.cs` | 通过 COM `IDataObject` 将拖入的虚拟文件落盘到临时目录 |
| `Helper/ImageClipboardHelper.cs` | 复制图片到剪贴板（仅写 PNG，保留透明）；`GetClipboardOpener()` 查询剪贴板占用进程，复制失败（`ExternalException`）时先记日志再弹窗 |
| `Helper/ControlsSearchHelper.cs` | 可视化树查找子控件（如定位 `ScrollViewer`） |
| `Helper/TextBoxHelper.cs` | 附加属性 `UpdateOnEnter`：回车时强制提交 `Text` 绑定 |
| `Extension/ContainerEx.cs` | StyletIoC `BuildUp` 扩展，注入后回调 `IInjectionAware.ParametersInjected` |
| `Converter/` | XAML 绑定用的 WPF `IValueConverter` 实现 |

### 图片加载与性能

- 图片懒加载；首批加载数量由 `UserSettingsData.FirstLoadPictureNum` 控制（默认 50），滚动时按 `TakePictureNumOneTime`（默认 20）追加
- FreeImage.Standard 处理非标准格式（WebP、PSD 等）；标准格式使用 `System.Drawing` / WPF `BitmapImage`
- 导入时计算感知哈希（`Shipwreck.Phash`），用于相似图搜索

### 主题与设计令牌

HandyControls 负责明暗切换，程序自己的配色令牌在 `Themes/` 维护。**禁止硬编码 `Color` / `Brush`**，一律引用资源键（`DynamicResource` 或 `StaticResource`）。

- **`Themes/AppTheme.cs`** — `ThemeMode` 枚举（`Light` / `Dark` / `System`）与唯一入口 `Apply(mode, accentIndex)`
  - 明 / 暗：`ThemeManager.Current.UsingSystemTheme = false` 后设 `ApplicationTheme`
  - 跟随系统：`UsingSystemTheme = true`，并监听 `SystemEvents.UserPreferenceChanged` 重新同步令牌
  - 强调色：6 种预设（`Tokens.Common.xaml` 的 `AppAccent0..5`），写入 `ThemeManager.Current.AccentColor`
  - **跟随系统时不下发自定义强调色**——HandyControl 会改用系统强调色；此时主题面板展示 `GetAccentColorFromSystem()` 的系统色，6 个预设色块禁用（`RootViewModel.IsAccentSelectable`）
- **`Themes/AppPalette.cs`** — 程序自有令牌：`AppPageBrush`、`AppCardBrush`、`AppSurfaceBrush`、`AppStrokeBrush`、`AppImageBackdropBrush`
  - 切换主题时**替换 `Application.Resources` 中同名的资源值**（新画刷实例）
  - ⚠️ 不要复用画刷实例改 `Color`：`ResourceDictionary` 会把放进去的 `Freezable` 冻结
- **`Themes/Tokens.Common.xaml`** — 常量与通用样式：圆角（`AppCardCorner` 10 / `AppPanelCorner` 12）、三档阴影（`AppCardShadow` / `AppHoverShadow` / `AppPopupShadow`）、强调色 `AppAccent0..5`、`AppCircleCheck`（圆形勾选框）、`AppRoundIconButton`（卡片悬浮圆钮）、`AppSegmentButton`、`AppAccentDot`（强调色色块）、`AppTagPill`、`AppCountPill`、「不添加」提示的三个画刷（`AppRejectChip*`）
- **`Themes/Overrides.xaml`** — 全局 `ToolTip` 样式、`AppCardWidthSlider`（状态栏卡片宽度滑块）、`AppThinProgress`（6px 细进度条）
- 合并顺序：`App.xaml` 在 `hc:ThemeResources` / `hc:Theme` 之后依次合并 `Tokens.Common.xaml`、`Overrides.xaml`；`App.OnStartup` 先调 `AppPalette.Register()`，`RootViewModel.ParametersInjected()` 再按已保存设置 `AppTheme.Apply(...)`
- 主题面板：`RootView.xaml` 右上角齿轮 → 明 / 暗 / 跟随系统 + 6 色强调色 + 恢复默认（`RootViewModel.ChangeTheme` / `ChangeAccent` / `ResetAppearance`）

### 图库界面（MainPageView）

主图库用 `hc:WaterfallPanel` 瀑布流（`DesiredLength` 绑 `CardWidth`，滚动懒加载依赖它，**不要改成等高网格**）。卡片样式为 `PictureCard`，状态语言如下：

| 状态 | 表现 |
|---|---|
| 默认 / 悬停 | 白卡 + 1px 描边 + 轻阴影；悬停上浮 2px 并加深阴影 |
| 选中 | **整卡** 2px 强调色描边（`DataTrigger` 改 `BorderThickness` / `BorderBrush`），不再有 ✓ 角标 |
| 添加模式·接受 | 左上角 `AppCircleCheck`：强调色填充 + 白勾 |
| 添加模式·未接受 | 圆形只剩灰色描边；图片与信息区降到 55% 不透明度，中央浮出「不添加」大字（深色底片，无图标） |
| 冲突（重复 / 相似） | 右上角红色文字角标（`ConflictText`），圆形勾禁用（灰、不描红），**不变暗** |
| 悬停快捷操作 | 右下角两个圆钮：贴片式打开 / 用外部程序打开；**添加图片界面不显示** |

- 图片顶角跟随卡片圆角、底部两角为直角：`controls:CornerClip.TopRadius="10"`
- 空图库：矢量插画 + 添加图片/文件夹按钮（由 `HasPictures` 取反控制）；首批加载先渲染骨架屏（`IsLoading`，`RefreshPicture` 用 `Dispatcher.BeginInvoke` 让骨架先出一帧）
- 状态栏：「N 张图片」+「已选 N」胶囊 + 卡片宽度滑块（120 ~ `MaxCardWidth`）
- 卡片右键菜单为**原生声明式 `MenuItem`**（与画布空白处菜单同一套样式，图标用主题画刷），普通 / 添加模式靠 `IsAddPictureMode` 切换可见性；批量操作用 `AcceptAdd()` / `RejectAdd()` 薄包装，避免 `CommandParameter="True"` 字符串直接传给 `bool` 参数；新增菜单项直接写 XAML
- `PictureSelectableItemWrapper` 提供派生状态 `IsRejected`、`ContentOpacity`、`ConflictText`；`AcceptToAdd` 的 setter 里手动 `NotifyOfPropertyChange` 通知它们（依赖 `Item.*`，Fody 侦测不到）

### 检查更新（UpdateView / UpdateViewModel）

「帮助 → 检测更新」打开，`LoadedAsync` 走完整流程：检查 → 拉取更新日志 → 自动下载 → 启动安装程序并退出。

- 状态机 `State`：`Checking` / `IsLatest` / `Updating` / `Error`；文案拆三层：`StateText`（标题）、`StateSubText`（一句说明）、`ErrorDetail`（异常原文，放淡红卡片）
- **更新日志**解析成 `ReleaseNote`（版本号 / 日期 / 是否当前版本 / 是否待升级的新版本 / 要点列表），用 `ItemsControl` 渲染（不用 Markdown）：
  - `IsLatest` 取**全部历史版本（不限条数）**，标题显示「更新历史」
  - `Updating` 只取到当前版本为止，标题显示「更新内容」
- 下载进度：`ReceivedBytes` / `TotalBytes` / `BytesPerSecond` → `DownloadProgressPercentText` 与 `DownloadProgressText`（已下载 / 总量 · 剩余时间）
- ⚠️ `NeedUpdateAsync` 失败后不能再把状态覆盖成「已是最新版本」，否则网络异常会伪装成"已最新"

## 重要约定

- **单实例**：通过 `App.xaml.cs` 中的命名 `Mutex` 强制单实例；第二次启动会激活已有窗口
- **错误处理**：`App.xaml.cs` 中有全局 `UnhandledException`（同步上报后退出）和
  `DispatcherUnhandledException`（`Handled = true`，后台上报、程序继续运行）处理器，仅 Release 注册
- **允许不安全代码**：用于 Win32 P/Invoke 和 FreeImage 互操作
- 中文（`zh-CN`）为默认语言；XAML 中所有 UI 字符串均为中文。按钮文案不用空格撑宽（写 `确定`，不写 `确    定`），宽度用 `Width` 控制
- 安装包使用 **Inno Setup** 构建（拖放相关已知问题见 `design/development.md`）
- **注释风格**：XML 文档注释 `<summary>` 标签后须换行、内容独立成行；
  注释简洁有重点、不啰嗦，单行过长则折行。
- **代码风格**以根目录 `.editorconfig` 为准，要点：不用 `var`（一律显式类型）、块级 `namespace { }`、
  `using` 放在命名空间外、优先主构造函数与集合表达式（`[]`）、`if` 等语句始终带大括号

## 界面开发注意事项（踩过的坑）

- **`Border` 不裁子元素**：`CornerRadius` 只影响自身描边/背景，图片依旧直角溢出 → 用 `Controls/CornerClip`
- **`ResourceDictionary` 会冻结 `Freezable`**：放进去的画刷不能再改 `Color`（抛"对象处于只读状态"）→ 切主题时替换资源值（`AppPalette.Apply`）
- **主题令牌要按"目标模式"判定**：刚设置 `ApplicationTheme` 时 `ActualApplicationTheme` 可能还是旧值，读它会导致令牌不切换
- **`DataTemplate.Triggers` 里用 `RelativeSource AncestorType` 不可靠**（卡片悬停浮层曾因此完全不出现）→ 触发器写进元素自己的 `Style`
- **`MenuItem.Icon` 内不要用 `RelativeSource AncestorType=MenuItem` 取 `Foreground`**：取不到，图标会因 `Stroke=null` 而不显示 → 直接引用主题画刷；危险色由外层 `Foreground` + 内层 `TemplateBinding` 传递
- **HandyControl 的 `ProgressBar` 自带百分比文字叠加**：需要纯净进度条时套自定义模板（`AppThinProgress`）
- **MdXaml 不适合结构化日志**：`MarkdownScrollViewer` 会把 `##` 与列表渲染得松散、样式难控 → 版本历史用 `ItemsControl` + `ReleaseNote` 渲染（MdXaml 包仍被引用，但没有控件使用）
- **Stylet `s:Action` 的 `CommandParameter` 是字符串**：传给 `int` / `bool` 形参会抛 `ArgumentException` → 用 `string` 形参自行解析，或加无参薄包装（如 `AcceptAdd` / `RejectAdd`）
- **Fody 只通知同类属性**：依赖 `Item.xxx` 的派生属性（`IsRejected`、`ContentOpacity`）Fody 侦测不到，需在 setter 里手动 `NotifyOfPropertyChange`
- **重复导入同一张图会命中 MD5 去重**：卡片显示「重复」角标且圆形勾禁用，属预期行为，不是 UI bug
- 设计稿在 `design/mockups/`（HTML + 渲染 PNG，不参与编译），验收截图在 `design/screens/`

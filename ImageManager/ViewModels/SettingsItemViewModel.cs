using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Windows.Forms;
using ImageManager.Settings;
using ImageManager.Tools;
using StyletIoC;

namespace ImageManager.ViewModels
{
    /// <summary>
    /// 设置项
    /// </summary>
    public class SettingsItemViewModel : PropertyChangedBase
    {
        private readonly IContainer _container;
        private readonly IWindowManager _windowManager;

        private readonly SettingsBase _data;
        private readonly PropertyInfo _property;
        private readonly SettingsItemAttribute _settingsItemAttribute;
        private readonly bool _isInteger;

        public string DisplayName => _settingsItemAttribute.DisplayName;
        public string Description => _settingsItemAttribute.Description;
        public SettingsEditorEnum Editor { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double TickFrequency { get; }
        public string Unit => _settingsItemAttribute.Unit ?? "";
        public string RangeText { get; } = "";
        public bool HasRange { get; }

        /// <summary>
        /// 是否为分组内最后一行，用于隐藏多余的分隔线。
        /// </summary>
        public bool IsLast { get; set; }

        public string ErrorMessage { get; set; } = "";

        public bool BoolValue
        {
            get => _property.GetValue(_data) is true;
            set => UpdateValue(value);
        }

        public double NumberValue
        {
            get => Convert.ToDouble(_property.GetValue(_data) ?? 0d, CultureInfo.InvariantCulture);
            set => UpdateValue(value);
        }

        public string NumberText
        {
            get => FormatNumber(NumberValue);
            set
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed))
                {
                    ErrorMessage = "请输入有效数字";
                    return;
                }
                NumberValue = parsed;
            }
        }

        public string TextValue
        {
            get => _property.GetValue(_data) as string ?? "";
            set => UpdateValue(value);
        }

        public string PathText
        {
            get => _property.GetValue(_data) as string ?? "";
            set => UpdateValue(value);
        }

        public SettingsItemViewModel(
            IContainer container,
            IWindowManager windowManager,
            SettingsBase data,
            PropertyInfo property,
            SettingsItemAttribute settingsItemAttribute)
        {
            _container = container;
            _windowManager = windowManager;
            _data = data;
            _property = property;
            _settingsItemAttribute = settingsItemAttribute;

            RangeAttribute? rangeAttribute = property.GetCustomAttribute<RangeAttribute>();
            if (rangeAttribute != null)
            {
                HasRange = true;
                Minimum = Convert.ToDouble(rangeAttribute.Minimum, CultureInfo.InvariantCulture);
                Maximum = Convert.ToDouble(rangeAttribute.Maximum, CultureInfo.InvariantCulture);
                _isInteger = IsIntegerType(property.PropertyType);
                TickFrequency = _isInteger ? 1 : 0.01;
                if (rangeAttribute.MinimumIsExclusive)
                {
                    Minimum += TickFrequency;
                }

                if (rangeAttribute.MaximumIsExclusive)
                {
                    Maximum -= TickFrequency;
                }

                RangeText = _isInteger
                    ? string.Format(CultureInfo.CurrentCulture, "{0:0} – {1:0}", Minimum, Maximum)
                    : string.Format(CultureInfo.CurrentCulture, "{0:0.00} – {1:0.00}", Minimum, Maximum);
            }

            SettingsEditorEnum editor = settingsItemAttribute.Editor;
            if (editor == SettingsEditorEnum.Auto)
            {
                editor = InferEditor(property);
            }
            Editor = editor;
        }

        public void OpenFolder()
        {
            string path = PathText;
            if (!Directory.Exists(path))
            {
                return;
            }

            _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"")
            {
                UseShellExecute = true
            });
        }

        public void ChangeFolder()
        {
            using FolderBrowserDialog dialog = new()
            {
                Description = "选择存储位置",
                SelectedPath = PathText,
                ShowNewFolderButton = true
            };
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            string newPath = dialog.SelectedPath;
            PathText = newPath;
        }

        private async void UpdateValue(object newValue)
        {
            ErrorMessage = "";
            object oldValue = _property.GetValue(_data)!;
            newValue = Convert.ChangeType(newValue, _property.PropertyType, CultureInfo.InvariantCulture);
            if (!ValidateValue(newValue, out string? error))
            {
                ErrorMessage = error;
                return;
            }
            if (Editor is SettingsEditorEnum.File or SettingsEditorEnum.Folder)
            {
                newValue = AppPaths.ResolvePath((string)newValue);
            }

            if (_settingsItemAttribute.AlertMessage != null)
            {
                string alertTitle = _settingsItemAttribute.NoticeTitle ?? "警告";
                string alertMessage = _settingsItemAttribute.AlertMessage;
                bool? res = DialogViewModel.Show(_container, alertTitle, alertMessage, "确定", "取消");
                if (res != true)
                {
                    return;
                }
            }

            if (_settingsItemAttribute.OnValueChange != null)
            {
                OnValueChangeFunc method = _settingsItemAttribute.OnValueChangeMethod(_data)!;
                string? errorMessage = null;
                bool result = await ProgressViewModel.RunAsync(_windowManager, (progress, cancellationToken) =>
                {
                    return method(oldValue, newValue, _data, progress, out errorMessage, cancellationToken);

                });
                if (!result)
                {
                    _ = DialogViewModel.Show(_container, "设置修改失败", errorMessage ?? "未知错误", "确定");
                    return;
                }
                //var progressViewModel = new ProgressViewModel((progress, cancellationToken) =>
                //{
                //    var result = method(
                //        oldValue,
                //        newValue,
                //        _data,
                //        progress,
                //        out var errorMessage,
                //        cancellationToken);
                //    if (!result)
                //    {
                //        DialogViewModel.Show(_container, "设置修改失败", errorMessage ?? "未知错误", "确定");
                //        return;
                //    }
                //    Execute.OnUIThread(done);
                //});
                //_container.BuildUpEx(progressViewModel);
                //_windowManager.ShowWindow(progressViewModel);
            }

            // 更新值
            _property.SetValue(_data, newValue);
            _data.Flush();

            if (_settingsItemAttribute.NeedRestart)
            {
                _ = DialogViewModel.Show(_container, "设置", "修改成功，程序将重启。", "确定");
                App.RestartApplication();
            }
        }

        private string FormatNumber(double value)
        {
            return _isInteger
                ? value.ToString("0", CultureInfo.CurrentCulture)
                : value.ToString("0.00", CultureInfo.CurrentCulture);
        }

        private bool ValidateValue(object? value, out string error)
        {
            List<ValidationResult> results = [];
            ValidationContext context = new(_data) { MemberName = _property.Name };
            if (!Validator.TryValidateProperty(value, context, results))
            {
                error = string.Join("\n", results.Select(r => r.ErrorMessage)) ?? "无效值";
                return false;
            }

            error = "";
            return true;
        }

        private static bool IsIntegerType(Type type)
        {
            if (type is null)
            {
                return false;
            }

            type = Nullable.GetUnderlyingType(type) ?? type;

            return type == typeof(sbyte)
                || type == typeof(byte)
                || type == typeof(short)
                || type == typeof(ushort)
                || type == typeof(int)
                || type == typeof(uint)
                || type == typeof(long)
                || type == typeof(ulong)
                || type == typeof(nint)
                || type == typeof(nuint)
                || type == typeof(BigInteger);
        }

        private static bool IsNumericType(Type type)
        {
            return IsIntegerType(type) ||
            type == typeof(float) || type == typeof(double) || type == typeof(decimal);
        }

        private static SettingsEditorEnum InferEditor(PropertyInfo property)
        {
            Type type = property.PropertyType;
            if (type == typeof(bool))
            {
                return SettingsEditorEnum.Toggle;
            }

            if (IsNumericType(type))
            {
                return SettingsEditorEnum.Number;
            }

            if (type.IsEnum)
            {
                return SettingsEditorEnum.Choice;
            }

            if (type == typeof(string))
            {
                FilePathAttribute? pathAttribute = property.GetCustomAttribute<FilePathAttribute>();
                return pathAttribute == null
                    ? SettingsEditorEnum.Text
                    : pathAttribute.Kind == SettingsPathKind.File
                    ? SettingsEditorEnum.File
                    : SettingsEditorEnum.Folder;
            }

            throw new NotSupportedException($"设置项 {property.Name} 的类型 {type.Name} 没有可用的编辑器");
        }
    }
}

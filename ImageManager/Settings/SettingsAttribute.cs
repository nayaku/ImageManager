using System.Reflection;

namespace ImageManager.Settings
{
    public delegate bool OnValueChangeFunc(
        object oldValue,
        object newValue,
        SettingsBase settings,
        ProcessProgress progress,
        out string? errorMessage,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 标记一个设置项，设置界面据此生成。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public class SettingsItemAttribute(string displayName, string description = "") : Attribute
    {
        private static readonly MethodInfo DelegateInvoke = typeof(OnValueChangeFunc).GetMethod("Invoke")!;
        private static readonly Type[] ParamTypes = Array.ConvertAll(DelegateInvoke.GetParameters(),
            p => p.ParameterType);
        /// <summary>
        /// 显示名称
        /// </summary>
        public string DisplayName { get; } = displayName;

        /// <summary>
        /// 描述内容
        /// </summary>
        public string Description { get; } = description;

        /// <summary>
        /// 警告
        /// </summary>
        public string? AlertMessage { get; set; }

        /// <summary>
        /// 警告标题
        /// </summary>
        public string? NoticeTitle { get; set; }

        /// <summary>
        /// 是否需要重启
        /// </summary>
        public bool NeedRestart { get; set; }

        /// <summary>
        /// 分组名称
        /// </summary>
        public string? Group { get; set; }

        /// <summary>
        /// 排序值，越小越靠前；分组顺序取组内最小值
        /// </summary>
        public int Order { get; set; }

        /// <summary>
        /// 数值单位，如 px
        /// </summary>
        public string? Unit { get; set; }

        /// <summary>
        /// 值改变时的回调方法名，返回 false 则不允许修改值
        /// </summary>
        public string? OnValueChange { get; set; }

        /// <summary>
        /// 编辑器类型
        /// </summary>
        public SettingsEditorEnum Editor { get; set; } = SettingsEditorEnum.Auto;

        public OnValueChangeFunc? OnValueChangeMethod(object obj)
        {
            if (string.IsNullOrWhiteSpace(OnValueChange))
            {
                return null;
            }

            Type targetType = obj.GetType();

            MethodInfo method = targetType.GetMethod(
                OnValueChange,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                ParamTypes,
                null)
                ?? throw new InvalidOperationException(
                    $"Method '{OnValueChange}' not found in type '{targetType.FullName}' " +
                    $"or has invalid signature.");
            return method.CreateDelegate<OnValueChangeFunc>();
        }
    }

    /// <summary>
    /// 设置编辑器类型。
    /// </summary>
    public enum SettingsEditorEnum
    {
        Auto = 0,
        Text,
        Number,
        Toggle,
        File,
        Folder,
        Choice
    }
}

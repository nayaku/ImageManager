using System.Reflection;
using System.Windows.Input;
using ImageManager.Settings;
using ImageManager.Tools.Extension;
using StyletIoC;
using Screen = Stylet.Screen;


namespace ImageManager.ViewModels
{
    /// <summary>
    /// 设置窗口：从 UserSettingsData 的标注生成界面。
    /// </summary>
    public class SettingsViewModel : Screen, IInjectionAware
    {
        [Inject]
        public IContainer Container { get; set; }
        [Inject]
        public IWindowManager WindowManager { get; set; }
        [Inject]
        public UserSettingsData UserSettings { get; set; }
        [Inject]
        public TempStateData TempStateData { get; set; }

        public BindableCollection<SettingsSectionViewModel> Sections { get; } = [];

        public bool IsMigrating => TempStateData.IsMigrating;

        public SettingsViewModel()
        {

        }

        public void WindowMouseDown()
        {
            // 消除焦点
            Keyboard.ClearFocus();
            FocusManager.SetFocusedElement(View, View);
        }

        public override Task<bool> CanCloseAsync()
        {
            return Task.FromResult(!IsMigrating);
        }

        protected override void OnClose()
        {
            UserSettings.Flush();
            base.OnClose();
        }

        public void ParametersInjected()
        {
            GenerateItems();
        }

        private void GenerateItems()
        {
            // 生成分组和行
            List<(PropertyInfo propertyInfo, SettingsItemAttribute settingsItemAttribute)> items = [];
            PropertyInfo[] properties = typeof(UserSettingsData)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance);
            foreach (PropertyInfo property in properties)
            {
                SettingsItemAttribute? attr = property.GetCustomAttribute<SettingsItemAttribute>();
                if (attr != null)
                {
                    items.Add((property, attr));
                }
            }

            IEnumerable<IGrouping<string?, (PropertyInfo propertyInfo, SettingsItemAttribute settingsItemAttribute)>> query = items
                .OrderBy(i => i.settingsItemAttribute.Order)
                .ThenBy(i => i.propertyInfo.MetadataToken)
                .GroupBy(i => i.settingsItemAttribute.Group);
            foreach (IGrouping<string?, (PropertyInfo propertyInfo, SettingsItemAttribute settingsItemAttribute)> group in query)
            {
                string sectionTitle = group.Key ?? "常规";
                List<SettingsItemViewModel> sectionItems = group
                    .Select(i =>
                    {
                        SettingsItemViewModel vm = new(
                            Container, WindowManager,
                            UserSettings, i.propertyInfo, i.settingsItemAttribute);
                        Container.BuildUpEx(vm);
                        return vm;
                    })
                    .ToList();
                if (sectionItems.Count > 0)
                {
                    sectionItems[^1].IsLast = true;
                }

                Sections.Add(new SettingsSectionViewModel(sectionTitle, sectionItems));
            }
        }
    }

    /// <summary>
    /// 设置窗口里的一个分组。
    /// </summary>
    public class SettingsSectionViewModel(
        string title,
        IEnumerable<SettingsItemViewModel> items)
    {
        public string Title { get; } = title;

        public BindableCollection<SettingsItemViewModel> Items { get; } = [.. items];
    }
}

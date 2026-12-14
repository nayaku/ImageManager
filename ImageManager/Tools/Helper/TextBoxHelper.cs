using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace ImageManager.Tools.Helper
{
    public static class TextBoxHelper
    {
        public static readonly DependencyProperty UpdateOnEnterProperty =
            DependencyProperty.RegisterAttached(
                "UpdateOnEnter",
                typeof(bool),
                typeof(TextBoxHelper),
                new PropertyMetadata(false, OnUpdateOnEnterChanged));

        public static bool GetUpdateOnEnter(DependencyObject obj)
        {
            return (bool)obj.GetValue(UpdateOnEnterProperty);
        }

        public static void SetUpdateOnEnter(DependencyObject obj, bool value)
        {
            obj.SetValue(UpdateOnEnterProperty, value);
        }

        private static void OnUpdateOnEnterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is TextBox textBox)
            {
                textBox.KeyDown -= TextBox_KeyDown;
                if ((bool)e.NewValue)
                {
                    textBox.KeyDown += TextBox_KeyDown;
                }
            }
        }

        private static void TextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is TextBox textBox)
            {
                // 获取 Text 属性的绑定表达式并强制更新源
                BindingExpression binding = textBox.GetBindingExpression(TextBox.TextProperty);
                binding?.UpdateSource();
            }
        }
    }
}

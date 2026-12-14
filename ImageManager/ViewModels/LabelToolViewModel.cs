using HandyControl.Controls;
using ImageManager.Data;
using ImageManager.Data.Model;
using StyletIoC;

namespace ImageManager.ViewModels
{
    public class LabelToolViewModel : PropertyChangedBase
    {
        [Inject]
        public required ImageContext Context { get; set; }
        public required List<Label> SelectedLabels { get; set; }
        public required string SearchText { get; set; }
        public required List<Label> SearchedLabels { get; set; }
        public void SearchStart()
        {
            SearchedLabels = Context.Labels
                .Where(l => l.Name.Contains(SearchText))
                .ToList();
        }
        public void LabelSelected(object sender, EventArgs e)
        {
            Tag tag = (Tag)sender;
            if (tag.IsSelected)
            {
                SelectedLabels.Add(SelectedLabels.Single(l => l.Name == tag.Content.ToString()));
            }
            else
            {
                _ = SelectedLabels.Remove(SelectedLabels.Single(l => l.Name == tag.Content.ToString()));
            }
        }

    }
}
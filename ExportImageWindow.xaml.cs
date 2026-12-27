using MicaWPF.Controls;
using System.Windows;

namespace MakuTweakerNew
{
    public partial class ExportImageWindow : MicaWindow
    {
        public bool Square { get; private set; }
        public int Category { get; private set; }
        public bool CopyOnly { get; private set; }

        public ExportImageWindow()
        {
            InitializeComponent();
            try
            {
                var loc = MainWindow.Localization.LoadLocalization(Properties.Settings.Default.lang ?? "en", "pci")["main"];
                string L(string k, string d) => loc.ContainsKey(k) ? loc[k].ToString() : d;
                Title = L("exporttitle", "Export PC specifications as image");
                txtTitle.Text = L("exporttitle", "Export PC specifications as image");
                txtDesc.Text = L("exportdesc", "The image is drawn over a blurred copy of your desktop wallpaper.");
                txtRatio.Text = L("ratio", "Aspect ratio");
                txtInclude.Text = L("include", "What to include");
                ratio169.Content = L("ratio169", "16:9 (1920×1080)");
                ratio11.Content = L("ratio11", "1:1 (1080×1080)");
                copyOnlyCheck.Content = L("copyonly", "Only copy the picture to the clipboard (do not save a file)");
                cancelBtn.Content = L("cancel", "Cancel");
                exportBtn.Content = L("export", "Export");
                cat0.Content = L("cat_all", "All 5 categories");
                cat1.Content = L("cat_cpu", "Processor only");
                cat2.Content = L("cat_ram", "Memory only");
                cat3.Content = L("cat_mb", "Motherboard only");
                cat4.Content = L("cat_gpu", "Graphics / Video only");
                cat5.Content = L("cat_storage", "Storage only");
            }
            catch { }
        }

        private void Export_Click(object sender, RoutedEventArgs e)
        {
            Square = ratio11.IsChecked == true;
            Category = categoryCombo.SelectedIndex;
            CopyOnly = copyOnlyCheck.IsChecked == true;
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

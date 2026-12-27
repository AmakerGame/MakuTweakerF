using MicaWPF.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MakuTweakerNew
{
    public partial class ProcessColumnsWindow : MicaWindow
    {
        public class ColumnItem : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;
            private bool _enabled;
            public string Key { get; set; } = "";
            public string Title { get; set; } = "";
            public bool Enabled
            {
                get => _enabled;
                set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled))); }
            }
        }

        private static readonly (string key, string title)[] AllColumns =
        {
            ("CPU", "col_cpu|CPU usage (%)"),
            ("Memory", "col_mem|Memory"),
            ("Disk", "col_disk|Disk activity"),
            ("Network", "col_net|Network activity"),
            ("PID", "col_pid|PID"),
            ("GPU", "col_gpu|GPU usage"),
            ("VRAM", "col_vram|Video memory")
        };

        private readonly ObservableCollection<ColumnItem> _items = new ObservableCollection<ColumnItem>();
        private Point _dragStart;
        private ColumnItem _dragItem;

        public ProcessColumnsWindow()
        {
            InitializeComponent();
            dynamic loc = null;
            try { loc = MainWindow.Localization.LoadLocalization(Properties.Settings.Default.lang ?? "en", "pmgr"); } catch { }
            string L(string k, string d)
            {
                try { if (loc != null && loc["main"] != null && loc["main"][k] != null) return loc["main"][k].ToString(); } catch { }
                return d;
            }
            Title = L("columnstitle", "Process columns");
            var saved = AppPrefs.Data.ProcessColumns ?? new List<string>();
            // Keep saved order first, then missing columns disabled at the end
            foreach (var key in saved)
            {
                var def = AllColumns.FirstOrDefault(c => c.key == key);
                if (def.key == null) continue;
                var parts = def.title.Split('|');
                _items.Add(new ColumnItem { Key = def.key, Title = L(parts[0], parts.Length > 1 ? parts[1] : def.key), Enabled = true });
            }
            foreach (var def in AllColumns)
                if (!_items.Any(i => i.Key == def.key))
                {
                    var parts = def.title.Split('|');
                    _items.Add(new ColumnItem { Key = def.key, Title = L(parts[0], parts.Length > 1 ? parts[1] : def.key), Enabled = false });
                }
            columnsList.ItemsSource = _items;
        }

        private void Save()
        {
            AppPrefs.Data.ProcessColumns = _items.Where(i => i.Enabled).Select(i => i.Key).ToList();
            AppPrefs.Save();
        }

        private void Check_Click(object sender, RoutedEventArgs e) => Save();

        private void Done_Click(object sender, RoutedEventArgs e) => Close();

        private void List_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragStart = e.GetPosition(null);
            _dragItem = (e.OriginalSource as FrameworkElement)?.DataContext as ColumnItem;
        }

        private void List_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dragItem == null) return;
            var pos = e.GetPosition(null);
            if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            DragDrop.DoDragDrop(columnsList, _dragItem, DragDropEffects.Move);
        }

        private void List_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }

        private void List_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(typeof(ColumnItem)) is not ColumnItem source) return;
            var target = (e.OriginalSource as FrameworkElement)?.DataContext as ColumnItem;
            if (target == null || target == source) return;
            int from = _items.IndexOf(source);
            int to = _items.IndexOf(target);
            if (from < 0 || to < 0) return;
            _items.Move(from, to);
            Save();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace ProcessManager
{
    // DTO для відображення процесу в ListView
    public class ProcessItem
    {
        public int Id { get; set; }
        public string ProcessName { get; set; } = string.Empty;
        public string MemoryMB { get; set; } = string.Empty;
        public int ThreadCount { get; set; }
        public string StartTimeStr { get; set; } = string.Empty;
        public Process Source { get; set; } = null!;
    }

    // DTO для потоку
    public class ThreadItem
    {
        public int Id { get; set; }
        public int CurrentPriority { get; set; }
        public string StartTimeStr { get; set; } = string.Empty;
    }

    public partial class MainWindow : Window
    {
        private readonly ObservableCollection<ProcessItem> _allProcesses = [];
        private readonly ICollectionView _view;
        private string _sortColumn = "";
        private bool _sortAscending = true;

        public MainWindow()
        {
            InitializeComponent();
            _view = CollectionViewSource.GetDefaultView(_allProcesses);
            LvProcesses.ItemsSource = _view;
            LoadProcesses();
        }

        // ─── Завантаження процесів ─────────────────────────────────────────────
        private void LoadProcesses()
        {
            _allProcesses.Clear();

            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    string memMB = (p.WorkingSet64 / 1024.0 / 1024.0).ToString("F1") + " MB";
                    string startTime = "";
                    try { startTime = p.StartTime.ToString("dd.MM.yyyy HH:mm:ss"); }
                    catch { startTime = "—"; }

                    _allProcesses.Add(new ProcessItem
                    {
                        Id = p.Id,
                        ProcessName = p.ProcessName,
                        MemoryMB = memMB,
                        ThreadCount = p.Threads.Count,
                        StartTimeStr = startTime,
                        Source = p
                    });
                }
                catch { /* пропускаємо процеси без доступу */ }
            }

            TxtCount.Text = $"Процесів: {_allProcesses.Count}";
            TxtStatus.Text = $"Оновлено: {DateTime.Now:HH:mm:ss}";
        }

        // ─── Кнопка "Оновити" ─────────────────────────────────────────────────
        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadProcesses();
            LvProcesses.UnselectAll();
            BtnKill.IsEnabled = false;
            ClearDetails();
        }

        // ─── Пошук/фільтр ─────────────────────────────────────────────────────
        private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            string q = TxtSearch.Text.Trim();
            _view.Filter = string.IsNullOrEmpty(q)
                ? null
                : (obj) =>
                {
                    var item = (ProcessItem)obj;
                    return item.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || item.Id.ToString().Contains(q, StringComparison.Ordinal);
                };
            TxtCount.Text = $"Показано: {_view.Cast<object>().Count()} / {_allProcesses.Count}";
        }

        // ─── Вибір процесу ────────────────────────────────────────────────────
        private void LvProcesses_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LvProcesses.SelectedItem is ProcessItem item)
            {
                BtnKill.IsEnabled = true;
                TxtSelected.Text = $"Вибрано: {item.ProcessName} (PID {item.Id})";
                ShowInfo(item);
            }
            else
            {
                BtnKill.IsEnabled = false;
                TxtSelected.Text = "";
            }
        }

        // ─── Вкладка "Інформація" ─────────────────────────────────────────────
        private void ShowInfo(ProcessItem item)
        {
            PanelInfo.Children.Clear();

            void AddRow(string label, string value)
            {
                var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var lbl = new TextBlock { Text = label, Foreground = System.Windows.Media.Brushes.Gray, FontSize = 11 };
                var val = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap, FontSize = 11 };

                Grid.SetColumn(lbl, 0); Grid.SetColumn(val, 1);
                grid.Children.Add(lbl); grid.Children.Add(val);
                PanelInfo.Children.Add(grid);
                PanelInfo.Children.Add(new Separator { Opacity = 0.3 });
            }

            Process p = item.Source;

            AddRow("PID:", p.Id.ToString());
            AddRow("Назва:", p.ProcessName);

            try { AddRow("Головний модуль:", p.MainModule?.FileName ?? "—"); } catch { AddRow("Головний модуль:", "доступ заборонено"); }
            AddRow("Пам'ять (WorkingSet):", (p.WorkingSet64 / 1024 / 1024) + " MB");
            AddRow("Віртуальна пам'ять:", (p.VirtualMemorySize64 / 1024 / 1024) + " MB");
            AddRow("Сторінкова пам'ять:", (p.PagedMemorySize64 / 1024 / 1024) + " MB");
            AddRow("Потоків:", p.Threads.Count.ToString());

            try { AddRow("Час запуску:", p.StartTime.ToString("dd.MM.yyyy HH:mm:ss")); } catch { AddRow("Час запуску:", "—"); }
            try { AddRow("Дескриптор:", p.Handle.ToString()); } catch { AddRow("Дескриптор:", "—"); }
        }

        // ─── Контекстне меню: Інформація ─────────────────────────────────────
        private void CmInfo_Click(object sender, RoutedEventArgs e)
        {
            if (LvProcesses.SelectedItem is ProcessItem item)
            {
                TabInfo.SelectedIndex = 0;
                ShowInfo(item);
            }
        }

        // ─── Контекстне меню: Потоки ──────────────────────────────────────────
        private void CmThreads_Click(object sender, RoutedEventArgs e)
        {
            if (LvProcesses.SelectedItem is not ProcessItem item) return;
            TabInfo.SelectedIndex = 1;
            LvThreads.Items.Clear();

            foreach (ProcessThread t in item.Source.Threads)
            {
                string startStr;
                try { startStr = t.StartTime.ToString("HH:mm:ss"); }
                catch { startStr = "—"; }

                LvThreads.Items.Add(new ThreadItem
                {
                    Id = t.Id,
                    CurrentPriority = t.CurrentPriority,
                    StartTimeStr = startStr
                });
            }
        }

        // ─── Контекстне меню: Модулі ──────────────────────────────────────────
        private void CmModules_Click(object sender, RoutedEventArgs e)
        {
            if (LvProcesses.SelectedItem is not ProcessItem item) return;
            TabInfo.SelectedIndex = 2;
            LvModules.Items.Clear();

            try
            {
                foreach (ProcessModule m in item.Source.Modules)
                {
                    LvModules.Items.Add(new
                    {
                        ModuleName = m.ModuleName,
                        FileName = m.FileName
                    });
                }
            }
            catch
            {
                MessageBox.Show("Немає доступу до модулів цього процесу.",
                    "Доступ заборонено", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ─── Завершення процесу ───────────────────────────────────────────────
        private void BtnKill_Click(object sender, RoutedEventArgs e)
        {
            if (LvProcesses.SelectedItem is not ProcessItem item) return;

            var result = MessageBox.Show(
                $"Завершити процес «{item.ProcessName}» (PID {item.Id})?",
                "Підтвердження", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes) return;

            try
            {
                item.Source.Kill();
                MessageBox.Show($"Процес {item.ProcessName} завершено.", "Готово",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                LoadProcesses();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Помилка: {ex.Message}", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ─── Експорт у текстовий файл ─────────────────────────────────────────
        private void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "processes",
                DefaultExt = ".txt",
                Filter = "Текстовий файл|*.txt"
            };

            if (dlg.ShowDialog() != true) return;

            using var sw = new StreamWriter(dlg.FileName, false, System.Text.Encoding.UTF8);
            sw.WriteLine($"Список процесів — {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
            sw.WriteLine(new string('=', 80));
            sw.WriteLine($"{"PID",-8} {"Назва",-30} {"Пам'ять",-14} {"Потоків",-10} {"Час запуску"}");
            sw.WriteLine(new string('-', 80));

            foreach (ProcessItem p in _allProcesses)
                sw.WriteLine($"{p.Id,-8} {p.ProcessName,-30} {p.MemoryMB,-14} {p.ThreadCount,-10} {p.StartTimeStr}");

            sw.WriteLine(new string('=', 80));
            sw.WriteLine($"Всього процесів: {_allProcesses.Count}");

            MessageBox.Show($"Файл збережено:\n{dlg.FileName}", "Експорт завершено",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // ─── Сортування за кліком на заголовок ───────────────────────────────
        private void GridHeader_Click(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is not GridViewColumnHeader header || header.Column == null) return;

            string col = (header.Column.DisplayMemberBinding as Binding)?.Path.Path ?? "";
            if (col == _sortColumn) _sortAscending = !_sortAscending;
            else { _sortColumn = col; _sortAscending = true; }

            _view.SortDescriptions.Clear();
            _view.SortDescriptions.Add(new SortDescription(col,
                _sortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending));
        }

        // ─── Очистка деталей ──────────────────────────────────────────────────
        private void ClearDetails()
        {
            PanelInfo.Children.Clear();
            PanelInfo.Children.Add(new TextBlock
            {
                Text = "Оберіть процес зі списку",
                Foreground = System.Windows.Media.Brushes.Gray,
                Margin = new Thickness(0, 20, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            LvThreads.Items.Clear();
            LvModules.Items.Clear();
        }
    }
}

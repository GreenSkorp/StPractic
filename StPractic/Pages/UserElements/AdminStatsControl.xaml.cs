using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Data.Entity;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace StPractic.Pages.UserElements
{
    public partial class AdminStatsControl : UserControl
    {
        private AdminReportData _lastReport;

        public AdminStatsControl()
        {
            InitializeComponent();
            Loaded += (s, e) => Refresh();
        }

        public void Refresh()
        {
            LoadAdminStats();
        }

        public void LoadAdminStats()
        {
            try
            {
                using (var db = new KIPLangEntities())
                {
                    int usersCount = db.users.Count();
                    int coursesCount = db.courses.Count();
                    int enrollmentsCount = db.enrollments.Count();
                    int reviewsCount = db.reviews.Count();
                    int lessonsCount = db.lessons.Count();
                    int testsCount = db.tests.Count();
                    int paymentsCount = db.payments.Count();
                    int languagesCount = db.languages.Count();
                    int achievementsCount = db.achievements.Count();

                    // Роли (учитываем английские и русские названия)
                    int students = 0, teachers = 0, admins = 0;
                    foreach (var u in db.users.Include("role").ToList())
                    {
                        if (RoleHelper.IsAdmin(u)) admins++;
                        else if (RoleHelper.IsTeacher(u)) teachers++;
                        else students++;
                    }

                    double? avgRating = null;
                    if (reviewsCount > 0)
                        avgRating = db.reviews.Average(r => (double?)r.rating);

                    var topCourses = db.courses
                        .Select(c => new
                        {
                            Title = c.title,
                            Enrollments = c.enrollments.Count()
                        })
                        .OrderByDescending(x => x.Enrollments)
                        .Take(5)
                        .ToList();

                    var sb = new StringBuilder();
                    sb.AppendLine($"Пользователей всего: {usersCount}");
                    sb.AppendLine($"  — Студентов: {students}");
                    sb.AppendLine($"  — Преподавателей: {teachers}");
                    sb.AppendLine($"  — Администраторов: {admins}");
                    sb.AppendLine();
                    sb.AppendLine($"Курсов: {coursesCount}");
                    sb.AppendLine($"Языков: {languagesCount}");
                    sb.AppendLine($"Уроков: {lessonsCount}");
                    sb.AppendLine($"Тестов: {testsCount}");
                    sb.AppendLine($"Записей на курсы: {enrollmentsCount}");
                    sb.AppendLine($"Платежей: {paymentsCount}");
                    sb.AppendLine($"Отзывов: {reviewsCount}");
                    if (avgRating.HasValue)
                        sb.AppendLine($"Средний рейтинг: {avgRating.Value:F2}");
                    sb.AppendLine($"Достижений (справочник): {achievementsCount}");
                    sb.AppendLine();
                    sb.AppendLine("Топ-5 курсов по числу записей:");
                    if (topCourses.Count == 0)
                        sb.AppendLine("  (нет данных)");
                    else
                    {
                        int i = 1;
                        foreach (var c in topCourses)
                            sb.AppendLine($"  {i++}. {c.Title} — {c.Enrollments}");
                    }

                    AdminStatsText.Text = sb.ToString();

                    _lastReport = new AdminReportData
                    {
                        GeneratedAt = DateTime.Now,
                        UsersTotal = usersCount,
                        Students = students,
                        Teachers = teachers,
                        Admins = admins,
                        Courses = coursesCount,
                        Languages = languagesCount,
                        Lessons = lessonsCount,
                        Tests = testsCount,
                        Enrollments = enrollmentsCount,
                        Payments = paymentsCount,
                        Reviews = reviewsCount,
                        AvgRating = avgRating,
                        Achievements = achievementsCount,
                        TopCourses = topCourses.Select(c => (c.Title ?? "", c.Enrollments)).ToList()
                    };
                }
            }
            catch (Exception ex)
            {
                AdminStatsText.Text = "Ошибка: " + ex.Message;
                _lastReport = null;
            }
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_lastReport == null)
            {
                LoadAdminStats();
                if (_lastReport == null)
                {
                    MessageBox.Show("Нет данных для экспорта. Сначала загрузите статистику.",
                        "Экспорт", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            var dlg = new SaveFileDialog
            {
                Title = "Экспорт отчёта администратора",
                Filter = "CSV (*.csv)|*.csv|Текстовый файл (*.txt)|*.txt",
                DefaultExt = ".csv",
                FileName = $"KIPLang_AdminReport_{DateTime.Now:yyyy-MM-dd_HH-mm}"
            };

            if (dlg.ShowDialog() != true)
                return;

            try
            {
                string path = dlg.FileName;
                bool asCsv = path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);

                if (asCsv)
                    WriteCsv(path, _lastReport);
                else
                    WriteText(path, _lastReport);

                MessageBox.Show($"Отчёт сохранён:\n{path}",
                    "Экспорт выполнен", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось сохранить файл:\n" + ex.Message,
                    "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static void WriteCsv(string path, AdminReportData r)
        {
            // UTF-8 BOM — Excel корректно открывает кириллицу
            using (var sw = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                sw.WriteLine("Показатель;Значение");
                sw.WriteLine($"Дата формирования;{r.GeneratedAt:yyyy-MM-dd HH:mm:ss}");
                sw.WriteLine($"Пользователей всего;{r.UsersTotal}");
                sw.WriteLine($"Студентов;{r.Students}");
                sw.WriteLine($"Преподавателей;{r.Teachers}");
                sw.WriteLine($"Администраторов;{r.Admins}");
                sw.WriteLine($"Курсов;{r.Courses}");
                sw.WriteLine($"Языков;{r.Languages}");
                sw.WriteLine($"Уроков;{r.Lessons}");
                sw.WriteLine($"Тестов;{r.Tests}");
                sw.WriteLine($"Записей на курсы;{r.Enrollments}");
                sw.WriteLine($"Платежей;{r.Payments}");
                sw.WriteLine($"Отзывов;{r.Reviews}");
                sw.WriteLine($"Средний рейтинг;{(r.AvgRating.HasValue ? r.AvgRating.Value.ToString("F2", CultureInfo.InvariantCulture) : "")}");
                sw.WriteLine($"Достижений;{r.Achievements}");
                sw.WriteLine();
                sw.WriteLine("Топ курсов;Количество записей");
                foreach (var item in r.TopCourses)
                    sw.WriteLine($"{EscapeCsv(item.Title)};{item.Count}");
            }
        }

        private static void WriteText(string path, AdminReportData r)
        {
            using (var sw = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                sw.WriteLine("KIPLang — отчёт администратора");
                sw.WriteLine($"Сформирован: {r.GeneratedAt:yyyy-MM-dd HH:mm:ss}");
                sw.WriteLine(new string('-', 40));
                sw.WriteLine($"Пользователей всего: {r.UsersTotal}");
                sw.WriteLine($"  Студентов: {r.Students}");
                sw.WriteLine($"  Преподавателей: {r.Teachers}");
                sw.WriteLine($"  Администраторов: {r.Admins}");
                sw.WriteLine($"Курсов: {r.Courses}");
                sw.WriteLine($"Языков: {r.Languages}");
                sw.WriteLine($"Уроков: {r.Lessons}");
                sw.WriteLine($"Тестов: {r.Tests}");
                sw.WriteLine($"Записей на курсы: {r.Enrollments}");
                sw.WriteLine($"Платежей: {r.Payments}");
                sw.WriteLine($"Отзывов: {r.Reviews}");
                if (r.AvgRating.HasValue)
                    sw.WriteLine($"Средний рейтинг: {r.AvgRating.Value:F2}");
                sw.WriteLine($"Достижений: {r.Achievements}");
                sw.WriteLine();
                sw.WriteLine("Топ-5 курсов по числу записей:");
                int i = 1;
                foreach (var item in r.TopCourses)
                    sw.WriteLine($"  {i++}. {item.Title} — {item.Count}");
            }
        }

        private static string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Contains(";") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            return value;
        }

        private class AdminReportData
        {
            public DateTime GeneratedAt { get; set; }
            public int UsersTotal { get; set; }
            public int Students { get; set; }
            public int Teachers { get; set; }
            public int Admins { get; set; }
            public int Courses { get; set; }
            public int Languages { get; set; }
            public int Lessons { get; set; }
            public int Tests { get; set; }
            public int Enrollments { get; set; }
            public int Payments { get; set; }
            public int Reviews { get; set; }
            public double? AvgRating { get; set; }
            public int Achievements { get; set; }
            public List<(string Title, int Count)> TopCourses { get; set; } = new List<(string, int)>();
        }
    }
}

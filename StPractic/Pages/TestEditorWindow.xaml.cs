using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace StPractic.Pages
{
    /// <summary>
    /// Создание и редактирование теста к уроку. У урока один тест, в нём любое число вопросов,
    /// у каждого вопроса любое число вариантов ответа и один правильный.
    /// </summary>
    public partial class TestEditorWindow : Window
    {
        public class AnswerVm : INotifyPropertyChanged
        {
            private string _text;
            private bool _isCorrect;

            public string Group { get; set; }

            public string Text
            {
                get { return _text; }
                set { _text = value; OnPropertyChanged(); }
            }

            public bool IsCorrect
            {
                get { return _isCorrect; }
                set { _isCorrect = value; OnPropertyChanged(); }
            }

            public event PropertyChangedEventHandler PropertyChanged;

            private void OnPropertyChanged([CallerMemberName] string name = null)
            {
                var handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs(name));
            }
        }

        public class QuestionVm : INotifyPropertyChanged
        {
            private string _text;
            private string _title;

            // Своя группа для переключателей: в каждом вопросе можно выбрать только один правильный ответ.
            public string Group { get; private set; }

            public ObservableCollection<AnswerVm> Answers { get; private set; }

            public QuestionVm()
            {
                Group = "q" + Guid.NewGuid().ToString("N");
                Answers = new ObservableCollection<AnswerVm>();
            }

            public string Title
            {
                get { return _title; }
                set { _title = value; OnPropertyChanged(); }
            }

            public string Text
            {
                get { return _text; }
                set { _text = value; OnPropertyChanged(); }
            }

            public AnswerVm AddAnswer(string text = "", bool correct = false)
            {
                var answer = new AnswerVm { Group = Group, Text = text, IsCorrect = correct };
                Answers.Add(answer);
                return answer;
            }

            public event PropertyChangedEventHandler PropertyChanged;

            private void OnPropertyChanged([CallerMemberName] string name = null)
            {
                var handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs(name));
            }
        }

        private readonly int _lessonId;
        private readonly string _lessonTitle;
        private readonly ObservableCollection<QuestionVm> _questions = new ObservableCollection<QuestionVm>();
        private int? _testId;

        /// <summary>true - тест сохранён или удалён (окно-родитель должно обновить список).</summary>
        public bool Saved { get; private set; }

        public TestEditorWindow(int lessonId, string lessonTitle)
        {
            InitializeComponent();

            _lessonId = lessonId;
            _lessonTitle = lessonTitle ?? "";
            QuestionsControl.ItemsSource = _questions;

            HeaderText.Text = string.IsNullOrEmpty(_lessonTitle) ? "Тест к уроку" : "Тест к уроку: " + _lessonTitle;

            // Создавать и править тесты могут преподаватель и администратор.
            if (!RoleHelper.CanTeach(MainWindow.CurrentUser))
            {
                MessageBox.Show("Создавать тесты могут только преподаватели и администраторы.", "Нет доступа");
                Loaded += (s, e) => Close();
                return;
            }

            LoadTest();
        }

        // ------------------------------- загрузка -------------------------------

        private void LoadTest()
        {
            try
            {
                using (var db = new KIPLangEntities())
                {
                    var test = db.tests.FirstOrDefault(t => t.lesson_id == _lessonId);

                    if (test == null)
                    {
                        TestTitleBox.Text = "Тест: " + _lessonTitle;
                        AddQuestion();   // сразу показываем первый пустой вопрос
                        return;
                    }

                    _testId = test.id;
                    TestTitleBox.Text = test.title;
                    DeleteTestBtn.Visibility = Visibility.Visible;

                    var questions = db.test_questions.Where(q => q.test_id == test.id).OrderBy(q => q.id).ToList();
                    foreach (var q in questions)
                    {
                        var vm = new QuestionVm { Text = q.question };
                        var answers = db.test_answers.Where(a => a.question_id == q.id).OrderBy(a => a.id).ToList();
                        foreach (var a in answers)
                            vm.AddAnswer(a.answer_text, a.is_correct);
                        _questions.Add(vm);
                    }

                    if (_questions.Count == 0) AddQuestion();
                    Renumber();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки теста:\n" + FullError(ex));
            }
        }

        // ------------------------ вопросы и варианты ответа ------------------------

        private QuestionVm AddQuestion()
        {
            var question = new QuestionVm();
            question.AddAnswer();
            question.AddAnswer();
            _questions.Add(question);
            Renumber();
            return question;
        }

        private void Renumber()
        {
            for (int i = 0; i < _questions.Count; i++)
                _questions[i].Title = "Вопрос " + (i + 1);
        }

        private void AddQuestion_Click(object sender, RoutedEventArgs e)
        {
            AddQuestion();
            // Прокручиваем к новому вопросу
            Dispatcher.BeginInvoke(new Action(() => QuestionsScroll.ScrollToEnd()), DispatcherPriority.Background);
        }

        private void RemoveQuestion_Click(object sender, RoutedEventArgs e)
        {
            var question = (sender as FrameworkElement)?.Tag as QuestionVm;
            if (question == null) return;

            _questions.Remove(question);
            Renumber();
        }

        private void AddAnswer_Click(object sender, RoutedEventArgs e)
        {
            var question = (sender as FrameworkElement)?.Tag as QuestionVm;
            if (question != null) question.AddAnswer();
        }

        private void RemoveAnswer_Click(object sender, RoutedEventArgs e)
        {
            var answer = (sender as FrameworkElement)?.Tag as AnswerVm;
            if (answer == null) return;

            foreach (var question in _questions)
            {
                if (question.Answers.Remove(answer)) break;
            }
        }

        // ------------------------------- сохранение -------------------------------

        /// <summary>Проверяет тест и возвращает список ошибок (пустой - всё в порядке).</summary>
        private List<string> Validate()
        {
            var errors = new List<string>();

            if (string.IsNullOrWhiteSpace(TestTitleBox.Text))
                errors.Add("• Введите название теста.");

            if (_questions.Count == 0)
                errors.Add("• Добавьте хотя бы один вопрос.");

            for (int i = 0; i < _questions.Count; i++)
            {
                var q = _questions[i];
                string prefix = "• Вопрос " + (i + 1) + ": ";

                if (string.IsNullOrWhiteSpace(q.Text))
                    errors.Add(prefix + "не заполнен текст вопроса.");

                if (q.Answers.Count < 2)
                    errors.Add(prefix + "нужно минимум 2 варианта ответа.");

                if (q.Answers.Any(a => string.IsNullOrWhiteSpace(a.Text)))
                    errors.Add(prefix + "есть пустые варианты ответа (заполните или удалите их).");

                if (q.Answers.Count(a => a.IsCorrect) != 1)
                    errors.Add(prefix + "отметьте один правильный вариант ответа.");

                var texts = q.Answers.Where(a => !string.IsNullOrWhiteSpace(a.Text)).Select(a => a.Text.Trim().ToLowerInvariant()).ToList();
                if (texts.Count != texts.Distinct().Count())
                    errors.Add(prefix + "варианты ответа повторяются.");
            }

            return errors;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var errors = Validate();
            if (errors.Count > 0)
            {
                MessageBox.Show("Исправьте ошибки в тесте:\n\n" + string.Join("\n", errors),
                    "Тест не сохранён", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                using (var db = new KIPLangEntities())
                // Всё сохраняется одной транзакцией: при ошибке старый тест остаётся нетронутым.
                using (var transaction = db.Database.BeginTransaction())
                {
                    string title = TestTitleBox.Text.Trim();
                    int testId;

                    var existing = db.tests.FirstOrDefault(t => t.lesson_id == _lessonId);
                    if (existing != null)
                    {
                        testId = existing.id;
                        db.Database.ExecuteSqlCommand("UPDATE tests SET title = @p0 WHERE id = @p1", title, testId);
                        DeleteQuestions(db, testId);   // вопросы пересоздаются заново, результаты студентов сохраняются
                    }
                    else
                    {
                        testId = db.Database.SqlQuery<int>(
                            "INSERT INTO tests (lesson_id, title) VALUES (@p0, @p1); SELECT CAST(SCOPE_IDENTITY() AS int)",
                            _lessonId, title).Single();
                    }

                    foreach (var q in _questions)
                    {
                        int questionId = db.Database.SqlQuery<int>(
                            "INSERT INTO test_questions (test_id, question, type) VALUES (@p0, @p1, @p2); SELECT CAST(SCOPE_IDENTITY() AS int)",
                            testId, q.Text.Trim(), "single").Single();

                        foreach (var a in q.Answers)
                        {
                            db.Database.ExecuteSqlCommand(
                                "INSERT INTO test_answers (question_id, answer_text, is_correct) VALUES (@p0, @p1, @p2)",
                                questionId, a.Text.Trim(), a.IsCorrect);
                        }
                    }

                    transaction.Commit();
                }

                Saved = true;
                MessageBox.Show("Тест сохранён. Вопросов: " + _questions.Count + ".", "Успех",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка сохранения теста:\n" + FullError(ex), "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DeleteTest_Click(object sender, RoutedEventArgs e)
        {
            if (!_testId.HasValue) return;

            if (MessageBox.Show(
                    "Удалить тест вместе с вопросами и результатами студентов?\nЭто действие нельзя отменить.",
                    "Удаление теста", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            try
            {
                using (var db = new KIPLangEntities())
                using (var transaction = db.Database.BeginTransaction())
                {
                    DeleteQuestions(db, _testId.Value);
                    db.Database.ExecuteSqlCommand("DELETE FROM test_results WHERE test_id = @p0", _testId.Value);
                    db.Database.ExecuteSqlCommand("DELETE FROM tests WHERE id = @p0", _testId.Value);
                    transaction.Commit();
                }

                Saved = true;
                MessageBox.Show("Тест удалён.", "Готово");
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка удаления теста:\n" + FullError(ex), "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Внешние ключи в БД без каскадного удаления, поэтому сначала удаляем ответы, затем вопросы.
        private static void DeleteQuestions(KIPLangEntities db, int testId)
        {
            db.Database.ExecuteSqlCommand(
                "DELETE FROM test_answers WHERE question_id IN (SELECT id FROM test_questions WHERE test_id = @p0)", testId);
            db.Database.ExecuteSqlCommand("DELETE FROM test_questions WHERE test_id = @p0", testId);
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private static string FullError(Exception ex)
        {
            string d = ex.Message;
            if (ex.InnerException != null) d += "\n" + ex.InnerException.Message;
            if (ex.InnerException != null && ex.InnerException.InnerException != null)
                d += "\n" + ex.InnerException.InnerException.Message;
            return d;
        }
    }
}

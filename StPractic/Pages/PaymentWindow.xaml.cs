using System;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace StPractic.Pages
{
    public partial class PaymentWindow : Window
    {
        private readonly int _courseId;
        private readonly int _userId;
        private readonly decimal _amount;
        private readonly string _courseTitle;

        private bool _formattingCard;
        private int _previousExpiryLength;

        public bool PaymentSuccess { get; private set; }

        public PaymentWindow(int courseId, int userId, string courseTitle, decimal amount)
        {
            InitializeComponent();

            _courseId = courseId;
            _userId = userId;
            _courseTitle = courseTitle ?? "Курс";
            _amount = amount;

            CourseTitleText.Text = _courseTitle;
            PriceText.Text = "$" + _amount.ToString("N0");

            UpdateWalletHint();
        }

        // ------------------------- переключение способа оплаты -------------------------

        private string SelectedMethod
        {
            get
            {
                var item = PaymentMethodCombo.SelectedItem as ComboBoxItem;
                return (item != null ? item.Tag as string : null) ?? PaymentValidator.MethodCard;
            }
        }

        private string SelectedWalletSystem
        {
            get
            {
                var item = WalletSystemCombo.SelectedItem as ComboBoxItem;
                return item != null ? item.Content as string : null;
            }
        }

        private void PaymentMethodCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Событие приходит и во время загрузки XAML, когда панелей ещё нет.
            if (CardPanel == null || WalletPanel == null || PhonePanel == null) return;

            string method = SelectedMethod;
            CardPanel.Visibility = method == PaymentValidator.MethodCard ? Visibility.Visible : Visibility.Collapsed;
            WalletPanel.Visibility = method == PaymentValidator.MethodWallet ? Visibility.Visible : Visibility.Collapsed;
            PhonePanel.Visibility = method == PaymentValidator.MethodPhone ? Visibility.Visible : Visibility.Collapsed;
        }

        private void WalletSystemCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateWalletHint();
        }

        private void UpdateWalletHint()
        {
            if (WalletHintText == null || WalletSystemCombo == null) return;

            switch (SelectedWalletSystem)
            {
                case "QIWI":
                    WalletHintText.Text = "Кошелёк QIWI привязан к номеру телефона: +7 900 123-45-67.";
                    break;
                case "WebMoney":
                    WalletHintText.Text = "Кошелёк WebMoney: буква Z, R, E или U и 12 цифр, например Z123456789012.";
                    break;
                default:
                    WalletHintText.Text = "Кошелёк ЮMoney: от 11 до 20 цифр, например 4100112345678901.";
                    break;
            }
        }

        // ------------------------------ маски ввода ------------------------------

        private static bool AllMatch(string text, string pattern)
        {
            return Regex.IsMatch(text ?? "", pattern);
        }

        private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !AllMatch(e.Text, "^[0-9]+$");
        }

        private void Holder_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !AllMatch(e.Text, @"^[A-Za-z .'\-]+$");
        }

        private void Expiry_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !AllMatch(e.Text, "^[0-9/]+$");
        }

        private void Wallet_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !AllMatch(e.Text, @"^[0-9A-Za-z+() \-]+$");
        }

        private void Phone_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = !AllMatch(e.Text, @"^[0-9+() \-]+$");
        }

        // Номер карты автоматически разбивается на группы по 4 цифры.
        private void CardNumberBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_formattingCard) return;
            _formattingCard = true;
            try
            {
                string text = CardNumberBox.Text;
                string grouped = PaymentValidator.GroupCardNumber(text);
                if (grouped != text)
                {
                    int fromEnd = text.Length - CardNumberBox.CaretIndex;
                    CardNumberBox.Text = grouped;
                    CardNumberBox.CaretIndex = Math.Max(0, grouped.Length - fromEnd);
                }
            }
            finally
            {
                _formattingCard = false;
            }
        }

        // После двух цифр месяца автоматически добавляется «/».
        private void ExpiryBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            string text = ExpiryBox.Text;
            if (text.Length == 2 && _previousExpiryLength < 2 && AllMatch(text, "^[0-9]{2}$"))
            {
                ExpiryBox.Text = text + "/";
                ExpiryBox.CaretIndex = ExpiryBox.Text.Length;
            }
            _previousExpiryLength = ExpiryBox.Text.Length;
        }

        // --------------------------------- кнопки ---------------------------------

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            PaymentSuccess = false;
            DialogResult = false;
            Close();
        }

        private void Pay_Click(object sender, RoutedEventArgs e)
        {
            string method = SelectedMethod;

            // Данные способа оплаты, которые будут сохранены в БД (остальные остаются NULL).
            string cardHolder = null, cardMasked = null, cardExpiry = null;
            string walletName = null, walletNumber = null, phoneNumber = null;

            var errors = new System.Collections.Generic.List<string>();
            string header;

            if (method == PaymentValidator.MethodCard)
            {
                header = "Проверьте данные карты:";
                errors = PaymentValidator.ValidateCard(
                    CardNumberBox.Text, CardHolderBox.Text, ExpiryBox.Text, CvcBox.Text, DateTime.Today);

                if (errors.Count == 0)
                {
                    cardHolder = CardHolderBox.Text.Trim();
                    cardMasked = PaymentValidator.MaskCardNumber(CardNumberBox.Text);   // полный номер и CVC не хранятся
                    cardExpiry = ExpiryBox.Text.Trim();
                }
            }
            else if (method == PaymentValidator.MethodWallet)
            {
                header = "Проверьте данные кошелька:";
                errors = PaymentValidator.ValidateWallet(SelectedWalletSystem, WalletNumberBox.Text);

                if (errors.Count == 0)
                {
                    walletName = SelectedWalletSystem;
                    walletNumber = PaymentValidator.NormalizeWallet(walletName, WalletNumberBox.Text);
                }
            }
            else
            {
                header = "Проверьте номер телефона:";
                errors = PaymentValidator.ValidatePhone(PhoneBox.Text);

                if (errors.Count == 0)
                    phoneNumber = PaymentValidator.NormalizePhone(PhoneBox.Text);
            }

            if (errors.Count > 0)
            {
                MessageBox.Show(
                    header + "\n\n" + string.Join("\n", errors),
                    "Неверный ввод",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            try
            {
                using (var db = new KIPLangEntities())
                {
                    if (db.enrollments.Any(en => en.user_id == _userId && en.course_id == _courseId))
                    {
                        MessageBox.Show("Вы уже записаны на этот курс.", "Информация");
                        PaymentSuccess = true;
                        DialogResult = true;
                        Close();
                        return;
                    }

                    // Платёж и запись на курс сохраняются вместе: либо оба действия, либо ни одного.
                    using (var transaction = db.Database.BeginTransaction())
                    {
                        db.Database.ExecuteSqlCommand(
                            "INSERT INTO payments (user_id, course_id, amount, payment_date, status, " +
                            "method, card_holder, card_number_masked, card_expiry, wallet_name, wallet_number, phone_number) " +
                            "VALUES (@user_id, @course_id, @amount, @payment_date, @status, " +
                            "@method, @card_holder, @card_number_masked, @card_expiry, @wallet_name, @wallet_number, @phone_number)",
                            new SqlParameter("@user_id", _userId),
                            new SqlParameter("@course_id", _courseId),
                            new SqlParameter("@amount", SqlDbType.Decimal) { Precision = 18, Scale = 0, Value = _amount },
                            new SqlParameter("@payment_date", SqlDbType.Date) { Value = DateTime.Today },
                            new SqlParameter("@status", "paid"),
                            Text("@method", method),
                            Text("@card_holder", cardHolder),
                            Text("@card_number_masked", cardMasked),
                            Text("@card_expiry", cardExpiry),
                            Text("@wallet_name", walletName),
                            Text("@wallet_number", walletNumber),
                            Text("@phone_number", phoneNumber));

                        db.Database.ExecuteSqlCommand(
                            "INSERT INTO enrollments (user_id, course_id, enrollment_date, status) " +
                            "VALUES (@user_id, @course_id, @enrollment_date, @status)",
                            new SqlParameter("@user_id", _userId),
                            new SqlParameter("@course_id", _courseId),
                            new SqlParameter("@enrollment_date", SqlDbType.Date) { Value = DateTime.Today },
                            new SqlParameter("@status", "active"));

                        transaction.Commit();
                    }
                }

                PaymentSuccess = true;
                MessageBox.Show(
                    "Оплата прошла успешно!\nВы записаны на курс «" + _courseTitle + "».",
                    "Успех",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                var sql = ex.GetBaseException() as SqlException;
                string details = ex.Message;
                if (ex.InnerException != null)
                    details += "\n\n" + ex.InnerException.Message;
                if (ex.InnerException != null && ex.InnerException.InnerException != null)
                    details += "\n\n" + ex.InnerException.InnerException.Message;

                // 207 - «неверное имя столбца»: в таблице payments нет новых столбцов способа оплаты.
                if (sql != null && sql.Number == 207)
                    details = "В таблице payments нет столбцов для способа оплаты.\n" +
                              "Выполните скрипт res\\Migration_PaymentMethods.sql в SQL Server Management Studio.\n\n" +
                              sql.Message;

                MessageBox.Show("Ошибка оплаты:\n" + details, "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Параметр-строка, который корректно передаёт NULL (простое null в ExecuteSqlCommand приводит к ошибке).
        private static SqlParameter Text(string name, string value)
        {
            return new SqlParameter(name, SqlDbType.NVarChar, 100)
            {
                Value = (object)value ?? DBNull.Value
            };
        }
    }
}

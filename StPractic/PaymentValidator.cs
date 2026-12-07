using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace StPractic
{
    /// <summary>
    /// Проверка и нормализация платёжных данных (без обращения к интерфейсу).
    /// Методы ValidateXxx возвращают список ошибок; пустой список - данные корректны.
    /// </summary>
    public static class PaymentValidator
    {
        public const string MethodCard = "card";
        public const string MethodWallet = "wallet";
        public const string MethodPhone = "phone";

        public static readonly string[] WalletSystems = { "ЮMoney", "QIWI", "WebMoney" };

        private static readonly Regex HolderRegex = new Regex(@"^[A-Za-z]+([ .'\-][A-Za-z]+)*$");
        private static readonly Regex ExpiryRegex = new Regex(@"^([0-9]{2})/([0-9]{2})$");
        private static readonly Regex WebMoneyRegex = new Regex(@"^[ZREU][0-9]{12}$");

        private static bool IsAsciiDigit(char c)
        {
            return c >= '0' && c <= '9';
        }

        /// <summary>Оставляет только цифры 0-9.</summary>
        public static string DigitsOnly(string text)
        {
            return new string((text ?? "").Where(IsAsciiDigit).ToArray());
        }

        /// <summary>1234567890123456 -> "1234 5678 9012 3456".</summary>
        public static string GroupCardNumber(string digits)
        {
            digits = DigitsOnly(digits);
            if (digits.Length > 19) digits = digits.Substring(0, 19);
            return Regex.Replace(digits, "(.{4})(?!$)", "$1 ");
        }

        // ------------------------------ банковская карта ------------------------------

        public static List<string> ValidateCard(string number, string holder, string expiry, string cvc, DateTime today)
        {
            var errors = new List<string>();

            string digits = (number ?? "").Replace(" ", "").Replace("-", "");
            if (digits.Length == 0)
                errors.Add("• Номер карты не заполнен");
            else if (!digits.All(IsAsciiDigit))
                errors.Add("• Номер карты должен содержать только цифры");
            else if (digits.Length < 13 || digits.Length > 19)
                errors.Add("• Номер карты: нужно от 13 до 19 цифр (сейчас " + digits.Length + ")");

            string name = (holder ?? "").Trim();
            if (name.Length == 0)
                errors.Add("• Имя владельца карты не заполнено");
            else if (name.Length < 3 || name.Length > 26 || !HolderRegex.IsMatch(name))
                errors.Add("• Имя владельца: латинские буквы, например IVAN IVANOV (3–26 символов)");

            string exp = (expiry ?? "").Trim();
            if (exp.Length == 0)
            {
                errors.Add("• Срок действия карты не заполнен");
            }
            else
            {
                Match m = ExpiryRegex.Match(exp);
                if (!m.Success)
                {
                    errors.Add("• Срок действия: формат ММ/ГГ (например 12/28)");
                }
                else
                {
                    int month = int.Parse(m.Groups[1].Value);
                    int year = 2000 + int.Parse(m.Groups[2].Value);
                    if (month < 1 || month > 12)
                        errors.Add("• Месяц срока действия должен быть от 01 до 12");
                    else if (new DateTime(year, month, DateTime.DaysInMonth(year, month)) < today.Date)
                        errors.Add("• Срок действия карты истёк");
                }
            }

            string code = (cvc ?? "").Trim();
            if (code.Length == 0)
                errors.Add("• CVC-код не заполнен");
            else if (!code.All(IsAsciiDigit))
                errors.Add("• CVC должен содержать только цифры");
            else if (code.Length < 3 || code.Length > 4)
                errors.Add("• CVC: нужно 3 или 4 цифры (сейчас " + code.Length + ")");

            return errors;
        }

        /// <summary>Номер карты для хранения в БД: виден только конец (**** **** **** 9012).</summary>
        public static string MaskCardNumber(string number)
        {
            string digits = DigitsOnly(number);
            string last4 = digits.Length >= 4 ? digits.Substring(digits.Length - 4) : digits;
            return "**** **** **** " + last4;
        }

        // ---------------------------- электронный кошелёк ----------------------------

        public static List<string> ValidateWallet(string system, string number)
        {
            var errors = new List<string>();
            string value = (number ?? "").Trim().Replace(" ", "");

            if (!WalletSystems.Contains(system))
            {
                errors.Add("• Выберите платёжную систему кошелька");
                return errors;
            }

            if (value.Length == 0)
            {
                errors.Add("• Номер кошелька не заполнен");
                return errors;
            }

            switch (system)
            {
                case "ЮMoney":
                    if (!value.All(IsAsciiDigit) || value.Length < 11 || value.Length > 20)
                        errors.Add("• Номер кошелька ЮMoney: от 11 до 20 цифр");
                    break;
                case "QIWI":
                    if (NormalizePhone(value) == null)
                        errors.Add("• Кошелёк QIWI привязан к номеру телефона: например +7 900 123-45-67");
                    break;
                case "WebMoney":
                    if (!WebMoneyRegex.IsMatch(value.ToUpperInvariant()))
                        errors.Add("• Кошелёк WebMoney: буква Z, R, E или U и 12 цифр (например Z123456789012)");
                    break;
            }
            return errors;
        }

        /// <summary>Номер кошелька в том виде, в каком он сохраняется в БД.</summary>
        public static string NormalizeWallet(string system, string number)
        {
            string value = (number ?? "").Trim().Replace(" ", "");
            if (system == "QIWI") return NormalizePhone(value) ?? value;
            if (system == "WebMoney") return value.ToUpperInvariant();
            return value;
        }

        // ------------------------------- номер телефона -------------------------------

        public static List<string> ValidatePhone(string phone)
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(phone))
                errors.Add("• Номер телефона не заполнен");
            else if (NormalizePhone(phone) == null)
                errors.Add("• Номер телефона: 11 цифр, например +7 900 123-45-67");
            return errors;
        }

        /// <summary>
        /// Приводит российский номер к виду +7XXXXXXXXXX. Принимает 8..., 7..., +7... и 10 цифр, начиная с 9.
        /// Возвращает null, если номер некорректен.
        /// </summary>
        public static string NormalizePhone(string phone)
        {
            string digits = DigitsOnly(phone);

            if (digits.Length == 11 && (digits[0] == '7' || digits[0] == '8'))
                digits = digits.Substring(1);
            else if (digits.Length != 10 || digits[0] != '9')
                return null;

            return "+7" + digits;
        }
    }
}

namespace StPractic
{
    /// <summary>
    /// Единое место для проверки ролей (в БД встречаются и английские, и русские названия).
    /// Администратор имеет все права преподавателя и студента.
    /// </summary>
    public static class RoleHelper
    {
        private static string Normalize(users user)
        {
            return (user == null ? "" : user.role.name ?? "").Trim().ToLowerInvariant();
        }

        public static bool IsAdmin(users user)
        {
            string r = Normalize(user);
            return r == "admin" || r == "администратор";
        }

        public static bool IsTeacher(users user)
        {
            string r = Normalize(user);
            return r == "teacher" || r == "преподаватель";
        }

        /// <summary>Права преподавателя: создание и правка курсов, уроки, тесты, студенты, статистика.</summary>
        public static bool CanTeach(users user)
        {
            return IsTeacher(user) || IsAdmin(user);
        }

        /// <summary>Права студента: запись и оплата курса, уроки, прогресс, достижения, отзывы.</summary>
        public static bool CanStudy(users user)
        {
            return user != null && (IsAdmin(user) || !IsTeacher(user));
        }
    }
}

using System;
using System.Data.SQLite;
using System.Security.Cryptography;
using System.Text;

namespace MyuSales.Data
{
    public static class Users
    {
        // Ortam değişkeni varsa onu kullan; yoksa sabit
        private static readonly string AdminKeyExpected =
            Environment.GetEnvironmentVariable("MYUSALES_ADMINKEY") ?? "16111997";

        private static void EnsureTable(SQLiteConnection con)
        {
            using var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Users(
    Username     TEXT PRIMARY KEY,
    PasswordHash TEXT NOT NULL,
    Salt         TEXT NOT NULL,
    CreatedAt    TEXT NOT NULL
);", con);
            cmd.ExecuteNonQuery();
        }

        public static bool ValidateLogin(string username, string password)
        {
            using var con = Database.OpenDb();   // <- yeni, kesin public
            EnsureTable(con);

            using var cmd = new SQLiteCommand("SELECT PasswordHash, Salt FROM Users WHERE Username=@u", con);
            cmd.Parameters.AddWithValue("@u", username);
            using var rd = cmd.ExecuteReader();
            if (!rd.Read()) return false;

            var hash = rd.GetString(0);
            var salt = rd.GetString(1);
            var calc = Hash(password, salt);

            // CS1501 düzeltmesi: doğru overload
            return string.Equals(hash, calc, StringComparison.OrdinalIgnoreCase);
        }

        public static void CreateUser(string username, string password, string adminKey)
        {
            if (!string.Equals(adminKey, AdminKeyExpected, StringComparison.Ordinal))
                throw new InvalidOperationException("AdminKey hatalı.");

            using var con = Database.OpenDb();   // <- yeni, kesin public
            EnsureTable(con);

            // kullanıcı var mı?
            using (var chk = new SQLiteCommand("SELECT 1 FROM Users WHERE Username=@u", con))
            {
                chk.Parameters.AddWithValue("@u", username);
                var exists = chk.ExecuteScalar();
                if (exists != null) throw new InvalidOperationException("Bu kullanıcı zaten var.");
            }

            var salt = Guid.NewGuid().ToString("N");
            var hash = Hash(password, salt);

            using var tx = con.BeginTransaction();
            using var ins = new SQLiteCommand(
                "INSERT INTO Users(Username,PasswordHash,Salt,CreatedAt) VALUES(@u,@h,@s,@t)", con, tx);
            ins.Parameters.AddWithValue("@u", username);
            ins.Parameters.AddWithValue("@h", hash);
            ins.Parameters.AddWithValue("@s", salt);
            ins.Parameters.AddWithValue("@t", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"));
            ins.ExecuteNonQuery();
            tx.Commit();
        }

        private static string Hash(string password, string salt)
        {
            using var sha = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes(salt + ":" + password);
            var digest = sha.ComputeHash(bytes);
            return BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
        }
    }
}

using System;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace MyuSales.Data
{
    public static class BackupService
    {
        private const int RetentionDays = 20;
        private static readonly string BackupBaseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "MyuSales",
            "backups"
        );
        private static readonly string LastBackupFile = Path.Combine(BackupBaseDir, ".lastbackup");
        private static readonly string DbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MyuSales.db");

        /// <summary>
        /// Ana kontrol ve yedekleme metodu. Her gün ilk başlatmada çağrılmalıdır.
        /// </summary>
        public static void CheckAndCreateBackup()
        {
            try
            {
                // Klasör yapısını oluştur
                if (!Directory.Exists(BackupBaseDir))
                {
                    Directory.CreateDirectory(BackupBaseDir);
                }

                // Son yedekleme tarihini kontrol et
                var lastBackupDate = GetLastBackupDate();
                var today = DateTime.Today;

                // Bugün yedek alınmamışsa yedek al
                if (lastBackupDate < today)
                {
                    CreateBackup();
                    SetLastBackupDate(today);
                }

                // Eski yedekleri temizle
                CleanOldBackups();
            }
            catch (Exception)
            {
                // Hata durumunda uygulama çalışmaya devam etmeli
                // Sessiz başarısızlık - loglama eklenebilir
            }
        }

        /// <summary>
        /// Yedek klasörü yolunu döndürür.
        /// </summary>
        public static string GetBackupDirectory()
        {
            return BackupBaseDir;
        }

        /// <summary>
        /// Son yedekleme tarihini okur.
        /// </summary>
        private static DateTime GetLastBackupDate()
        {
            try
            {
                if (File.Exists(LastBackupFile))
                {
                    var content = File.ReadAllText(LastBackupFile).Trim();
                    if (DateTime.TryParse(content, out var date))
                    {
                        return date.Date;
                    }
                }
            }
            catch
            {
                // Dosya okuma hatası
            }

            // Dosya yoksa veya okunamazsa, bugünden önceki bir tarih döndür
            return DateTime.MinValue;
        }

        /// <summary>
        /// Son yedekleme tarihini kaydeder.
        /// </summary>
        private static void SetLastBackupDate(DateTime date)
        {
            try
            {
                File.WriteAllText(LastBackupFile, date.ToString("yyyy-MM-dd"));
            }
            catch
            {
                // Dosya yazma hatası - sessiz başarısızlık
            }
        }

        /// <summary>
        /// Yedek dosyası oluşturur.
        /// </summary>
        private static void CreateBackup()
        {
            if (!File.Exists(DbPath))
            {
                return; // Veritabanı dosyası yoksa yedek alınamaz
            }

            var today = DateTime.Today;
            var backupFileName = $"MyuSales_{today:yyyy-MM-dd}.db";
            var backupPath = Path.Combine(BackupBaseDir, backupFileName);

            // Aynı gün yedek varsa üzerine yazma (güvenlik için)
            if (File.Exists(backupPath))
            {
                return;
            }

            try
            {
                // VACUUM INTO kullanarak temiz bir yedek oluştur
                using var con = new SQLiteConnection($"Data Source={DbPath};Version=3;");
                con.Open();
                using var cmd = new SQLiteCommand("VACUUM INTO @file;", con);
                cmd.Parameters.AddWithValue("@file", backupPath);
                cmd.ExecuteNonQuery();
            }
            catch
            {
                // VACUUM INTO başarısız olursa normal kopyalama yap
                try
                {
                    File.Copy(DbPath, backupPath, overwrite: false);
                }
                catch
                {
                    // Kopyalama da başarısız olursa sessiz başarısızlık
                }
            }
        }

        /// <summary>
        /// 20 günden eski yedekleri siler.
        /// </summary>
        private static void CleanOldBackups()
        {
            try
            {
                if (!Directory.Exists(BackupBaseDir))
                {
                    return;
                }

                var cutoffDate = DateTime.Today.AddDays(-RetentionDays);
                var backupFiles = Directory.GetFiles(BackupBaseDir, "MyuSales_*.db");

                foreach (var file in backupFiles)
                {
                    try
                    {
                        var fileName = Path.GetFileName(file);
                        // Dosya adından tarihi çıkar: MyuSales_YYYY-MM-DD.db
                        if (fileName.StartsWith("MyuSales_") && fileName.EndsWith(".db"))
                        {
                            var datePart = fileName.Substring(9, fileName.Length - 12); // "MyuSales_".Length = 9, ".db".Length = 3
                            if (DateTime.TryParse(datePart, out var fileDate))
                            {
                                if (fileDate < cutoffDate)
                                {
                                    File.Delete(file);
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Dosya silme hatası - devam et
                    }
                }
            }
            catch
            {
                // Klasör okuma hatası - sessiz başarısızlık
            }
        }
    }
}

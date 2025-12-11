using System;
using System.Data.SQLite;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32; // WPF dialogları
using MyuSales.Data;

namespace MyuSales.Views.Settings
{
    public partial class BackupView : UserControl
    {
        private string? _targetFolder;
        private string? _restoreFile;
        private string DbPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MyuSales.db");

        public BackupView()
        {
            InitializeComponent();
            UpdateSampleName();
        }

        // ---------- YEDEK AL ----------
        private void UpdateSampleName()
        {
            var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            LblSample.Text = $"MyuSales_{ts}.db";
        }

        private void PickFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Forms yok: OpenFileDialog hilesiyle klasör yolu seçimi
                var dlg = new OpenFileDialog
                {
                    Title = "Yedek klasörünü seçin",
                    CheckFileExists = false,
                    CheckPathExists = true,
                    FileName = "Klasör Seç" // sahte ad
                };
                if (dlg.ShowDialog() == true)
                {
                    var folder = Path.GetDirectoryName(dlg.FileName);
                    if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
                    {
                        _targetFolder = folder;
                        TxtFolder.Text = _targetFolder;
                        BtnBackup.IsEnabled = true;
                        LblStatus.Text = "";
                        BtnOpenFolder.Visibility = Visibility.Collapsed;
                        UpdateSampleName();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Klasör seçimi açılamadı: " + ex.Message);
            }
        }

        private void Backup_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_targetFolder) || !Directory.Exists(_targetFolder))
            { MessageBox.Show("Önce hedef klasörü seçin."); return; }

            if (!File.Exists(DbPath))
            { MessageBox.Show("Veritabanı bulunamadı: " + DbPath); return; }

            try
            {
                var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var dest = Path.Combine(_targetFolder!, $"MyuSales_{ts}.db");

                // Kilit riskine karşı VACUUM INTO; olmazsa kopya
                try
                {
                    using var con = new SQLiteConnection($"Data Source={DbPath};Version=3;");
                    con.Open();
                    using var cmd = new SQLiteCommand("VACUUM INTO @file;", con);
                    cmd.Parameters.AddWithValue("@file", dest);
                    cmd.ExecuteNonQuery();
                }
                catch
                {
                    File.Copy(DbPath, dest, overwrite: false);
                }

                LblStatus.Text = $"Yedek alındı: {dest}";
                BtnOpenFolder.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                LblStatus.Text = "Hata: " + ex.Message;
                BtnOpenFolder.Visibility = Visibility.Collapsed;
            }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(_targetFolder) && Directory.Exists(_targetFolder))
            {
                try { Process.Start("explorer.exe", _targetFolder); }
                catch (Exception ex) { MessageBox.Show("Klasör açılamadı: " + ex.Message); }
            }
        }

        // ---------- GERİ YÜKLE ----------
        private void PickRestoreFile_Click(object sender, RoutedEventArgs e)
        {
            var backupDir = BackupService.GetBackupDirectory();
            var initialDir = Directory.Exists(backupDir) ? backupDir : null;

            var dlg = new OpenFileDialog
            {
                Title = "Yedek (.db) dosyasını seçin",
                Filter = "SQLite veritabanı (*.db)|*.db|Tüm dosyalar (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false,
                InitialDirectory = initialDir
            };
            if (dlg.ShowDialog() == true)
            {
                _restoreFile = dlg.FileName;
                TxtRestoreFile.Text = _restoreFile;
                LblRestoreStatus.Text = "";
                BtnRestore.IsEnabled = true;
            }
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_restoreFile) || !File.Exists(_restoreFile))
            { MessageBox.Show("Önce bir yedek dosyası seçin."); return; }

            try
            {
                // Kullanımdaki bağlantılar varsa serbest bırak
                try { SQLiteConnection.ClearAllPools(); } catch { }
                GC.Collect();
                GC.WaitForPendingFinalizers();

                var appFolder = Path.GetDirectoryName(DbPath)!;
                Directory.CreateDirectory(appFolder);

                var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var backupCurrent = Path.Combine(appFolder, $"MyuSales_before_restore_{ts}.db");

                if (File.Exists(DbPath))
                {
                    // Mevcut veritabanını güvenli bir isimle yedekle
                    File.Copy(DbPath, backupCurrent, overwrite: false);
                }

                // Seçilen yedeği aktif veritabanı olarak kopyala (üzerine yaz)
                File.Copy(_restoreFile!, DbPath, overwrite: true);

                LblRestoreStatus.Text = "Geri yükleme tamamlandı. Uygulamayı kapatıp açmanız önerilir.";
            }
            catch (Exception ex)
            {
                LblRestoreStatus.Text = "Geri yükleme hatası: " + ex.Message;
            }
        }
    }
}

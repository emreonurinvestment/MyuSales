using System;
using System.Windows;
using System.Windows.Media.Animation;
using MyuSales.Data;

namespace MyuSales.Views.Auth
{
    public partial class LoginWindow : Window
    {
        public LoginWindow()
        {
            InitializeComponent();
        }

        // --- UI animasyonları ---
        private void ShowLogin()
        {
            Chooser.Visibility = Visibility.Collapsed;
            RegisterPanel.Visibility = Visibility.Collapsed;
            LoginPanel.Visibility = Visibility.Visible;
            ((Storyboard)FindResource("SlideLoginIn")).Begin();
        }
        private void ShowRegister()
        {
            Chooser.Visibility = Visibility.Collapsed;
            LoginPanel.Visibility = Visibility.Collapsed;
            RegisterPanel.Visibility = Visibility.Visible;
            ((Storyboard)FindResource("SlideRegisterIn")).Begin();
        }
        private void BackToChooser()
        {
            LoginPanel.Visibility = Visibility.Collapsed;
            RegisterPanel.Visibility = Visibility.Collapsed;
            Chooser.Visibility = Visibility.Visible;
            LblLoginErr.Visibility = Visibility.Collapsed;
            LblRegErr.Visibility = Visibility.Collapsed;
        }

        // --- Buttons ---
        private void BtnShowLogin_Click(object sender, RoutedEventArgs e) => ShowLogin();
        private void BtnShowRegister_Click(object sender, RoutedEventArgs e) => ShowRegister();
        private void BtnBack_Click(object sender, RoutedEventArgs e) => BackToChooser();

        private void BtnLogin_Click(object sender, RoutedEventArgs e)
        {
            LblLoginErr.Visibility = Visibility.Collapsed;
            var u = (TxtLoginUser.Text ?? "").Trim();
            var p = TxtLoginPass.Password ?? "";

            if (u.Length == 0 || p.Length == 0)
            {
                LblLoginErr.Text = "Kullanıcı ve şifre zorunlu";
                LblLoginErr.Visibility = Visibility.Visible;
                return;
            }

            try
            {
                if (Users.ValidateLogin(u, p))
                {
                    // Başarılı login → MainWindow aç
                    var main = new MyuSales.MainWindow();
                    Application.Current.MainWindow = main;
                    main.Show();
                    this.Close();
                }
                else
                {
                    LblLoginErr.Text = "Geçersiz kullanıcı veya şifre";
                    LblLoginErr.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                LblLoginErr.Text = "Hata: " + ex.Message;
                LblLoginErr.Visibility = Visibility.Visible;
            }
        }

        private void BtnRegister_Click(object sender, RoutedEventArgs e)
        {
            LblRegErr.Visibility = Visibility.Collapsed;
            var u = (TxtRegUser.Text ?? "").Trim();
            var p = TxtRegPass.Password ?? "";
            var k = TxtRegAdminKey.Password ?? "";

            if (u.Length < 3) { FailReg("Kullanıcı adı en az 3 karakter"); return; }
            if (p.Length < 4) { FailReg("Şifre en az 4 karakter"); return; }
            if (k.Length == 0) { FailReg("AdminKey zorunlu"); return; }

            try
            {
                Users.CreateUser(u, p, k); // AdminKey doğrulamalı
                MessageBox.Show("Kayıt başarılı. Şimdi giriş yapabilirsiniz.", "Bilgi",
                                MessageBoxButton.OK, MessageBoxImage.Information);
                BackToChooser();
                ShowLogin();
            }
            catch (Exception ex)
            {
                FailReg(ex.Message);
            }
        }

        private void FailReg(string msg)
        {
            LblRegErr.Text = msg;
            LblRegErr.Visibility = Visibility.Visible;
        }
    }
}

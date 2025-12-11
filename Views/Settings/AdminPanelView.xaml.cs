using System.Windows.Controls;

namespace MyuSales.Views.Settings
{
    public partial class AdminPanelView : UserControl
    {
        public AdminPanelView(int initialTabIndex = 0)
        {
            InitializeComponent();
            Loaded += (_, __) => Tabs.SelectedIndex = initialTabIndex;
        }
    }
}

using System.Windows;
using System.Windows.Controls;

namespace PFCWpf
{
    public partial class DashboardView : UserControl
    {
        public DashboardView()
        {
            InitializeComponent();
        }

        private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            SchemeFolderService.OpenSchemeFolder();
        }
    }
}

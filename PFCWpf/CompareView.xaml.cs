using System.Windows;
using System.Windows.Controls;

namespace PFCWpf
{
    public partial class CompareView : UserControl
    {
        public CompareView()
        {
            InitializeComponent();
        }

        private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            SchemeFolderService.OpenSchemeFolder();
        }
    }
}

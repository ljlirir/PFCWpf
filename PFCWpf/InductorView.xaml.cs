using System.Windows;
using System.Windows.Controls;

namespace PFCWpf
{
    public partial class InductorView : UserControl
    {
        public InductorView()
        {
            InitializeComponent();
        }

        private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            SchemeFolderService.OpenSchemeFolder();
        }
    }
}

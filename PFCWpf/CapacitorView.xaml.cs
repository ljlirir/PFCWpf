using System.Windows;
using System.Windows.Controls;

namespace PFCWpf
{
    public partial class CapacitorView : UserControl
    {
        public CapacitorView()
        {
            InitializeComponent();
        }

        private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            SchemeFolderService.OpenSchemeFolder();
        }
    }
}

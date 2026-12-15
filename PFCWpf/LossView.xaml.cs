using System.Windows;
using System.Windows.Controls;

namespace PFCWpf
{
    public partial class LossView : UserControl
    {
        public LossView()
        {
            InitializeComponent();
        }

        private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            SchemeFolderService.OpenSchemeFolder();
        }
    }
}

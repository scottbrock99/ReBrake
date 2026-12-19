// --------------------------------------------------------------------------------------------------------------------
// <copyright file="RemuxView.xaml.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   Interaction logic for RemuxView.xaml
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Views
{
    using System;
    using System.ComponentModel;
    using System.Linq;
    using System.Windows;
    using System.Windows.Input;

    using HandBrakeWPF.Commands;
    using HandBrakeWPF.Helpers;
    using HandBrakeWPF.ViewModels;

    public partial class RemuxView : Window
    {
        public RemuxView()
        {
            this.InitializeComponent();
            this.InputBindings.Add(new InputBinding(new CloseWindowCommand(this), new KeyGesture(Key.W, ModifierKeys.Control)));
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            WindowHelper.SetDarkMode(this);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (this.DataContext is RemuxViewModel vm && vm.IsRunning)
            {
                MessageBoxResult r = MessageBox.Show(this, "A remux is still running. It will keep going in the background; you can reopen this window from the Remux button.\n\nClose the window?", "ReBrake", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }

            base.OnClosing(e);
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private async void Window_Drop(object sender, DragEventArgs e)
        {
            if (!(this.DataContext is RemuxViewModel vm) || vm.IsRunning || !(e.Data.GetData(DataFormats.FileDrop) is string[] paths))
            {
                return;
            }

            string[] subtitles = paths.Where(RemuxViewModel.IsSubtitleFile).ToArray();
            string[] others = paths.Except(subtitles).ToArray();

            if (others.Length > 0)
            {
                await vm.AddPathsAsync(others);
            }

            if (subtitles.Length > 0)
            {
                if (vm.SelectedItem == null)
                {
                    MessageBox.Show(this, "Select a video in the queue first, then drop subtitle files onto the window to add them to it.", "ReBrake", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                await vm.AddSubtitlePathsAsync(vm.SelectedItem, subtitles);
            }
        }
    }
}

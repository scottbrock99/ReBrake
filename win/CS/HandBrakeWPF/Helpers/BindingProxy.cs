// --------------------------------------------------------------------------------------------------------------------
// <copyright file="BindingProxy.cs" company="HandBrake Project (http://handbrake.fr)">
//   This file is part of the HandBrake source code - It may be used under the terms of the GNU General Public License.
// </copyright>
// <summary>
//   Lets elements outside the visual tree (e.g. DataGrid column headers) bind to a DataContext.
// </summary>
// --------------------------------------------------------------------------------------------------------------------

namespace HandBrakeWPF.Helpers
{
    using System.Windows;

    /// <summary>
    /// Declared as a resource with Data="{Binding}", it carries the window's DataContext so that
    /// DataGrid column headers (which can't see the grid's DataContext) can bind through it.
    /// </summary>
    public class BindingProxy : Freezable
    {
        public static readonly DependencyProperty DataProperty =
            DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy), new UIPropertyMetadata(null));

        public object Data
        {
            get => this.GetValue(DataProperty);
            set => this.SetValue(DataProperty, value);
        }

        protected override Freezable CreateInstanceCore() => new BindingProxy();
    }
}

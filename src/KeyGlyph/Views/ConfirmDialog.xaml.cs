using System;
using System.Windows;

namespace KeyGlyph.Views;

public partial class ConfirmDialog : Window
{
    private ConfirmDialog(Window owner, string title, string description, string action)
    {
        InitializeComponent();
        Owner = owner;
        Title = Heading.Text = title;
        Description.Text = description;
        AcceptAction.Content = action;
    }

    internal static bool Ask(Window owner, string title, string description, string action) =>
        new ConfirmDialog(owner, title, description, action).ShowDialog() == true;

    private void WindowReady(object? sender, EventArgs e) => WindowLayout.Prepare(this);
    private void AcceptClick(object sender, RoutedEventArgs e) => DialogResult = true;
    private void CancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}

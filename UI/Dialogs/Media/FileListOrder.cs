using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CMD_BOX_GUI.UI.Dialogs;

internal static class FileListOrder
{
    internal static void Attach(ListBox queue, List<string> files, Button up, Button down, Button remove, Action<int> refresh)
    {
        void Move(int from, int to)
        {
            if (from < 0 || from >= files.Count || to < 0 || to >= files.Count || from == to) return;
            string file = files[from];
            files.RemoveAt(from);
            files.Insert(to, file);
            refresh(to);
        }

        up.Click += (_, _) => Move(queue.SelectedIndex, queue.SelectedIndex - 1);
        down.Click += (_, _) => Move(queue.SelectedIndex, queue.SelectedIndex + 1);
        remove.Click += (_, _) =>
        {
            int index = queue.SelectedIndex;
            if (index < 0) return;
            files.RemoveAt(index);
            refresh(index);
        };

        double startY = 0;
        ListBoxItem? dragged = null;
        queue.PreviewMouseLeftButtonDown += (_, e) =>
        {
            startY = e.GetPosition(queue).Y;
            dragged = ItemsControl.ContainerFromElement(queue, e.OriginalSource as DependencyObject) as ListBoxItem;
        };
        queue.PreviewMouseMove += (_, e) =>
        {
            if (dragged == null || e.LeftButton != MouseButtonState.Pressed ||
                Math.Abs(e.GetPosition(queue).Y - startY) < SystemParameters.MinimumVerticalDragDistance) return;
            var item = dragged;
            dragged = null;
            DragDrop.DoDragDrop(queue, item, DragDropEffects.Move);
        };
        queue.Drop += (_, e) =>
        {
            if (e.Data.GetData(typeof(ListBoxItem)) is not ListBoxItem item) return;
            var target = ItemsControl.ContainerFromElement(queue, e.OriginalSource as DependencyObject);
            Move(queue.Items.IndexOf(item), target == null ? files.Count - 1 : queue.Items.IndexOf(target));
        };
    }
}

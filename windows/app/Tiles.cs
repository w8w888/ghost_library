// A grid of equal tiles that only creates the ones on screen, so thousands of ghosts scroll smoothly.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace GhostLibrary
{
    public class TilePanel : VirtualizingPanel, IScrollInfo
    {
        public static readonly DependencyProperty TileWidthProperty = DependencyProperty.Register("TileWidth", typeof(double), typeof(TilePanel), new FrameworkPropertyMetadata(180.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty TileHeightProperty = DependencyProperty.Register("TileHeight", typeof(double), typeof(TilePanel), new FrameworkPropertyMetadata(220.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public double TileWidth { get { return (double)GetValue(TileWidthProperty); } set { SetValue(TileWidthProperty, value); } }
        public double TileHeight { get { return (double)GetValue(TileHeightProperty); } set { SetValue(TileHeightProperty, value); } }
        Size view, all;
        double top;
        public int Columns { get; private set; }
        public TilePanel() { Columns = 1; }

        int Count { get { var o = ItemsControl.GetItemsOwner(this); return o == null ? 0 : o.Items.Count; } }
        double Wide { get { return Math.Max(TileWidth, view.Width / Columns); } }       // spare room is shared out

        protected override Size MeasureOverride(Size room)
        {
            double w = double.IsInfinity(room.Width) ? TileWidth * 3 : room.Width, h = double.IsInfinity(room.Height) ? 600 : room.Height;
            Columns = Math.Max(1, (int)(w / TileWidth));
            int n = Count, rows = (n + Columns - 1) / Columns;
            view = new Size(w, h);
            all = new Size(w, rows * TileHeight);
            top = Math.Max(0, Math.Min(top, all.Height - h));
            if (ScrollOwner != null) ScrollOwner.InvalidateScrollInfo();

            var children = InternalChildren;            // must be read before the generator is used
            var maker = ItemContainerGenerator;
            int first = Math.Max(0, (int)(top / TileHeight) - 1) * Columns, last = Math.Min(n - 1, ((int)((top + h) / TileHeight) + 2) * Columns - 1);
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var at = new GeneratorPosition(i, 0);
                int item = maker.IndexFromGeneratorPosition(at);
                if (item >= first && item <= last) continue;
                if (children[i].IsKeyboardFocusWithin) continue;        // scrolling mustn't lose the user's place
                maker.Remove(at, 1);
                RemoveInternalChildRange(i, 1);
            }
            if (last >= first)
            {
                var start = maker.GeneratorPositionFromIndex(first);
                int child = start.Offset == 0 ? start.Index : start.Index + 1;
                using (maker.StartAt(start, GeneratorDirection.Forward, true))
                    for (int i = first; i <= last; i++, child++)
                    {
                        bool fresh;
                        var c = (UIElement)maker.GenerateNext(out fresh);
                        if (c == null) break;
                        if (!fresh) continue;
                        if (child >= children.Count) AddInternalChild(c); else InsertInternalChild(child, c);
                        maker.PrepareItemContainer(c);
                    }
            }
            foreach (UIElement c in children) c.Measure(new Size(Wide, TileHeight));
            return new Size(w, double.IsInfinity(room.Height) ? all.Height : Math.Min(h, Math.Max(all.Height, 0)));
        }
        protected override Size ArrangeOverride(Size size)
        {
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int item = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                InternalChildren[i].Arrange(new Rect(item % Columns * Wide, item / Columns * TileHeight - top, Wide, TileHeight));
            }
            return size;
        }
        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs e)
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove || e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Replace)
                RemoveInternalChildRange(e.Position.Index, e.ItemUICount);
            base.OnItemsChanged(sender, e);
            InvalidateMeasure();
        }
        protected override void BringIndexIntoView(int i)
        {
            if (i < 0 || i >= Count) return;
            double y = i / Columns * TileHeight;
            if (y < top) SetVerticalOffset(y); else if (y + TileHeight > top + view.Height) SetVerticalOffset(y + TileHeight - view.Height);
            UpdateLayout();
        }

        public ScrollViewer ScrollOwner { get; set; }
        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; }
        public double ExtentHeight { get { return all.Height; } }
        public double ExtentWidth { get { return all.Width; } }
        public double ViewportHeight { get { return view.Height; } }
        public double ViewportWidth { get { return view.Width; } }
        public double HorizontalOffset { get { return 0; } }
        public double VerticalOffset { get { return top; } }
        public void SetHorizontalOffset(double x) { }
        public void SetVerticalOffset(double y)
        {
            y = Math.Max(0, Math.Min(y, all.Height - view.Height));
            if (double.IsNaN(y) || y == top) return;
            top = y;
            if (ScrollOwner != null) ScrollOwner.InvalidateScrollInfo();
            InvalidateMeasure();
        }
        public void LineUp() { SetVerticalOffset(top - 40); }
        public void LineDown() { SetVerticalOffset(top + 40); }
        public void PageUp() { SetVerticalOffset(top - view.Height); }
        public void PageDown() { SetVerticalOffset(top + view.Height); }
        public void MouseWheelUp() { SetVerticalOffset(top - 40 * SystemParameters.WheelScrollLines); }
        public void MouseWheelDown() { SetVerticalOffset(top + 40 * SystemParameters.WheelScrollLines); }
        public void LineLeft() { }
        public void LineRight() { }
        public void PageLeft() { }
        public void PageRight() { }
        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }
        public Rect MakeVisible(Visual v, Rect r)
        {
            for (int i = 0; i < InternalChildren.Count; i++)
                if (InternalChildren[i] == v || InternalChildren[i].IsAncestorOf(v))
                {
                    double y = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0)) / Columns * TileHeight;
                    if (y < top) SetVerticalOffset(y); else if (y + TileHeight > top + view.Height) SetVerticalOffset(y + TileHeight - view.Height);
                    break;
                }
            return r;
        }

        /// <summary>Gives a list tiles of this size, and arrow keys that move the way they look.</summary>
        public static void Use(ListBox list, double w, double h)
        {
            var f = new FrameworkElementFactory(typeof(TilePanel));
            f.SetValue(TileWidthProperty, w);
            f.SetValue(TileHeightProperty, h);
            list.ItemsPanel = new ItemsPanelTemplate(f);
            ScrollViewer.SetCanContentScroll(list, true);
            list.PreviewKeyDown += (o, e) =>
            {
                var p = Find(list);
                if (p == null || list.Items.Count == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
                int page = Math.Max(1, (int)(p.view.Height / h)) * p.Columns, at = list.SelectedIndex, to;
                switch (e.Key)
                {
                    case Key.Left: to = at - 1; break;
                    case Key.Right: to = at + 1; break;
                    case Key.Up: to = at - p.Columns; break;
                    case Key.Down: to = at + p.Columns; break;
                    case Key.PageUp: to = Math.Max(0, at - page); break;
                    case Key.PageDown: to = Math.Min(list.Items.Count - 1, at + page); break;
                    case Key.Home: to = 0; break;
                    case Key.End: to = list.Items.Count - 1; break;
                    default: return;
                }
                e.Handled = true;
                if (at < 0) to = 0;
                if (to < 0 || to >= list.Items.Count) return;
                list.SelectedIndex = to;
                p.BringIndexIntoView(to);
                var c = list.ItemContainerGenerator.ContainerFromIndex(to) as UIElement;
                if (c != null) c.Focus();
            };
        }
        public static TilePanel Find(DependencyObject o)
        {
            if (o is TilePanel) return (TilePanel)o;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var f = Find(VisualTreeHelper.GetChild(o, i)); if (f != null) return f; }
            return null;
        }
    }
}

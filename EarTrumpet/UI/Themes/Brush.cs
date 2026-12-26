using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;

namespace EarTrumpet.UI.Themes
{
    public static class Brush
    {
        // Weak keys: a window's visual tree must stay collectible after the window closes.
        // A strong Dictionary<DependencyObject, ...> here kept every themed element alive for
        // the whole process lifetime (and each window creates new elements every time it opens).
        private static readonly Dictionary<string, ConditionalWeakTable<DependencyObject, ThemeBindingInfo<System.Windows.Media.Brush>>> _bindingInfo =
            new Dictionary<string, ConditionalWeakTable<DependencyObject, ThemeBindingInfo<System.Windows.Media.Brush>>>();
        private static bool _themeChangeSubscribed;

        // .NET Framework's ConditionalWeakTable cannot be enumerated, so the refresh pass needs
        // its own weak list. Entries are removed lazily as the GC collects their elements.
        private static readonly List<WeakReference<ThemeBindingInfo<System.Windows.Media.Brush>>> _themeBindings =
            new List<WeakReference<ThemeBindingInfo<System.Windows.Media.Brush>>>();
        private static int _addsSincePrune;

        private static void ImplementPropertyChanged(string propertyName, DependencyObject dependencyObject, object newValue)
        {
            var value = (string)newValue;

            if (!_bindingInfo.TryGetValue(propertyName, out var bindings))
            {
                bindings = new ConditionalWeakTable<DependencyObject, ThemeBindingInfo<System.Windows.Media.Brush>>();
                _bindingInfo[propertyName] = bindings;
            }

            if (bindings.TryGetValue(dependencyObject, out var outgoing))
            {
                bindings.Remove(dependencyObject);
                outgoing.Leaving();
            }

            if (!string.IsNullOrWhiteSpace(value))
            {
                var binding = new ThemeBindingInfo<System.Windows.Media.Brush>(dependencyObject, value, propertyName, BrushValueParser.Parse);
                bindings.Add(dependencyObject, binding);
                _themeBindings.Add(new WeakReference<ThemeBindingInfo<System.Windows.Media.Brush>>(binding));

                // One application-lifetime subscription refreshes every live binding. Per-element
                // lambdas/events used to root ThemeBindingInfo instances even after their element died.
                if (!_themeChangeSubscribed)
                {
                    Manager.Current.ThemeChanged += RefreshThemeBindings;
                    _themeChangeSubscribed = true;
                }

                if (++_addsSincePrune >= 128)
                {
                    _addsSincePrune = 0;
                    PruneDeadThemeBindings();
                }
            }
        }

        private static void RefreshThemeBindings()
        {
            for (var i = _themeBindings.Count - 1; i >= 0; i--)
            {
                if (_themeBindings[i].TryGetTarget(out var binding))
                {
                    binding.Refresh();
                }
                else
                {
                    _themeBindings.RemoveAt(i);
                }
            }
        }

        private static void PruneDeadThemeBindings()
        {
            _themeBindings.RemoveAll(reference => !reference.TryGetTarget(out var ignored));
        }

        public static string GetForeground(DependencyObject obj) => (string)obj.GetValue(ForegroundProperty);
        public static void SetForeground(DependencyObject obj, string value) => obj.SetValue(ForegroundProperty, value);
        public static readonly DependencyProperty ForegroundProperty =
        DependencyProperty.RegisterAttached("Foreground", typeof(string), typeof(Brush), new PropertyMetadata("", ForegroundChanged));
        private static void ForegroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ImplementPropertyChanged("Foreground", d, e.NewValue);

        public static string GetBackground(DependencyObject obj) => (string)obj.GetValue(BackgroundProperty);
        public static void SetBackground(DependencyObject obj, string value) => obj.SetValue(BackgroundProperty, value);
        public static readonly DependencyProperty BackgroundProperty =
        DependencyProperty.RegisterAttached("Background", typeof(string), typeof(Brush), new PropertyMetadata("", BackgroundChanged));
        private static void BackgroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ImplementPropertyChanged("Background", d, e.NewValue);

        public static string GetBorderBrush(DependencyObject obj) => (string)obj.GetValue(BorderBrushProperty);
        public static void SetBorderBrush(DependencyObject obj, string value) => obj.SetValue(BorderBrushProperty, value);
        public static readonly DependencyProperty BorderBrushProperty =
        DependencyProperty.RegisterAttached("BorderBrush", typeof(string), typeof(Brush), new PropertyMetadata("", BorderBrushChanged));
        private static void BorderBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ImplementPropertyChanged("BorderBrush", d, e.NewValue);

        public static string GetStroke(DependencyObject obj) => (string)obj.GetValue(StrokeProperty);
        public static void SetStroke(DependencyObject obj, string value) => obj.SetValue(StrokeProperty, value);
        public static readonly DependencyProperty StrokeProperty =
        DependencyProperty.RegisterAttached("Stroke", typeof(string), typeof(Brush), new PropertyMetadata("", StrokeChanged));
        private static void StrokeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ImplementPropertyChanged("Stroke", d, e.NewValue);

        public static string GetFill(DependencyObject obj) => (string)obj.GetValue(FillProperty);
        public static void SetFill(DependencyObject obj, string value) => obj.SetValue(FillProperty, value);
        public static readonly DependencyProperty FillProperty =
        DependencyProperty.RegisterAttached("Fill", typeof(string), typeof(Brush), new PropertyMetadata("", FillChanged));
        private static void FillChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ImplementPropertyChanged("Fill", d, e.NewValue);

        public static string GetSelectionBrush(DependencyObject obj) => (string)obj.GetValue(SelectionBrushProperty);
        public static void SetSelectionBrush(DependencyObject obj, string value) => obj.SetValue(SelectionBrushProperty, value);
        public static readonly DependencyProperty SelectionBrushProperty =
        DependencyProperty.RegisterAttached("SelectionBrush", typeof(string), typeof(Brush), new PropertyMetadata("", SelectionBrushChanged));
        private static void SelectionBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ImplementPropertyChanged("SelectionBrush", d, e.NewValue);

        public static string GetCaretBrush(DependencyObject obj) => (string)obj.GetValue(CaretBrushProperty);
        public static void SetCaretBrush(DependencyObject obj, string value) => obj.SetValue(CaretBrushProperty, value);
        public static readonly DependencyProperty CaretBrushProperty =
        DependencyProperty.RegisterAttached("CaretBrush", typeof(string), typeof(Brush), new PropertyMetadata("", CaretBrushChanged));
        private static void CaretBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ImplementPropertyChanged("CaretBrush", d, e.NewValue);
    }
}

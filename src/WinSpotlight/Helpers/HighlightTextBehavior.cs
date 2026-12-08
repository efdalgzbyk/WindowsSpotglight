using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace WinSpotlight.Helpers;

/// <summary>
/// Attached behavior that renders fuzzy-matched character indices inside a TextBlock
/// with bold accent styling, falling back to zero-allocation plain Text when no highlights exist.
/// </summary>
public static class HighlightTextBehavior
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text",
        typeof(string),
        typeof(HighlightTextBehavior),
        new PropertyMetadata(string.Empty, OnHighlightInputsChanged));

    public static readonly DependencyProperty MatchedIndicesProperty = DependencyProperty.RegisterAttached(
        "MatchedIndices",
        typeof(IReadOnlyList<int>),
        typeof(HighlightTextBehavior),
        new PropertyMetadata(null, OnHighlightInputsChanged));

    public static readonly DependencyProperty HighlightBrushProperty = DependencyProperty.RegisterAttached(
        "HighlightBrush",
        typeof(Brush),
        typeof(HighlightTextBehavior),
        new PropertyMetadata(null, OnHighlightInputsChanged));

    public static readonly DependencyProperty IsHighlightEnabledProperty = DependencyProperty.RegisterAttached(
        "IsHighlightEnabled",
        typeof(bool),
        typeof(HighlightTextBehavior),
        new PropertyMetadata(true, OnHighlightInputsChanged));

    public static string GetText(DependencyObject obj) => (string)obj.GetValue(TextProperty);
    public static void SetText(DependencyObject obj, string value) => obj.SetValue(TextProperty, value);

    public static IReadOnlyList<int>? GetMatchedIndices(DependencyObject obj) => (IReadOnlyList<int>?)obj.GetValue(MatchedIndicesProperty);
    public static void SetMatchedIndices(DependencyObject obj, IReadOnlyList<int>? value) => obj.SetValue(MatchedIndicesProperty, value);

    public static Brush? GetHighlightBrush(DependencyObject obj) => (Brush?)obj.GetValue(HighlightBrushProperty);
    public static void SetHighlightBrush(DependencyObject obj, Brush? value) => obj.SetValue(HighlightBrushProperty, value);

    public static bool GetIsHighlightEnabled(DependencyObject obj) => (bool)obj.GetValue(IsHighlightEnabledProperty);
    public static void SetIsHighlightEnabled(DependencyObject obj, bool value) => obj.SetValue(IsHighlightEnabledProperty, value);

    private static void OnHighlightInputsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock textBlock)
        {
            return;
        }

        string text = GetText(textBlock) ?? string.Empty;
        IReadOnlyList<int>? indices = GetMatchedIndices(textBlock);
        bool enabled = GetIsHighlightEnabled(textBlock);

        textBlock.Inlines.Clear();

        if (!enabled || string.IsNullOrEmpty(text) || indices is null || indices.Count == 0)
        {
            textBlock.Text = text;
            return;
        }

        Brush accent = GetHighlightBrush(textBlock)
            ?? (Application.Current?.TryFindResource("AccentBrush") as Brush)
            ?? Brushes.CornflowerBlue;

        // Build contiguous highlighted/normal runs to minimize inline element count
        var matchSet = new HashSet<int>(indices);
        int i = 0;
        while (i < text.Length)
        {
            bool isMatch = matchSet.Contains(i);
            int start = i;
            while (i < text.Length && matchSet.Contains(i) == isMatch)
            {
                i++;
            }

            string segment = text[start..i];
            if (isMatch)
            {
                textBlock.Inlines.Add(new Run(segment)
                {
                    Foreground = accent,
                    FontWeight = FontWeights.Bold
                });
            }
            else
            {
                textBlock.Inlines.Add(new Run(segment));
            }
        }
    }
}

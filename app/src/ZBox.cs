// Zapret (C#) — окна-вопросы и сообщения в стиле Zapret вместо стандартных окон Windows.
// Пиксельный заголовок, кнопки как в приложении; в тексте можно ставить ссылки: [текст](https://…)
using System;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace ZapretCS
{
    partial class MainUi
    {
        // стили кнопок берём прямо из Main.xaml — выглядят так же, как в приложении
        static string boxStyles;
        static string BoxStyles()
        {
            if (boxStyles != null) return boxStyles;
            string main = Res("Main.xaml");
            Func<string, string> grab = key =>
            {
                int i = main.IndexOf("<Style x:Key=\"" + key + "\"", StringComparison.Ordinal);
                int j = i < 0 ? -1 : main.IndexOf("</Style>", i, StringComparison.Ordinal);
                return i < 0 || j < 0 ? "" : main.Substring(i, j - i + 8);
            };
            return boxStyles = grab("Btn") + grab("AccentBtn");
        }

        Window BoxFrame(string title, bool warn, out StackPanel body, out StackPanel buttons)
        {
            if (fontUri == null) try { fontUri = Px.PrepareFont(GuiDir); } catch { }
            string xaml =
@"<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
  Title='Zapret' Width='460' SizeToContent='Height' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
  ResizeMode='NoResize' FontFamily='Segoe UI' Foreground='#E6E8EE' UseLayoutRounding='True' TextOptions.TextFormattingMode='Display'>
  <Window.Resources>" + BoxStyles() + @"</Window.Resources>
  <Grid Margin='6,6,12,12'>
    <Border Background='#08090B' Margin='6,6,-6,-6'/>
    <Border x:Name='Frame' Background='#1A1D24' BorderBrush='#2E3340' BorderThickness='2'>
      <StackPanel Margin='22,18,22,18'>
        <StackPanel Orientation='Horizontal' Margin='0,0,0,12'>
          <Border x:Name='Mark' Width='10' Height='10' Background='#3DDC97' VerticalAlignment='Center' Margin='0,0,10,0'/>
          <TextBlock x:Name='Head' FontFamily='" + (fontUri ?? "Segoe UI") + @"' TextOptions.TextRenderingMode='Aliased' FontSize='18' VerticalAlignment='Center'/>
        </StackPanel>
        <StackPanel x:Name='Body'/>
        <StackPanel x:Name='Buttons' Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,18,0,0'/>
      </StackPanel>
    </Border>
  </Grid>
</Window>";
            var w = (Window)XamlReader.Parse(Theme.Apply(xaml));
            ((TextBlock)w.FindName("Head")).Text = Translate.T(title);
            if (warn) ((Border)w.FindName("Mark")).Background = Theme.B("#FFB547");
            body = (StackPanel)w.FindName("Body");
            buttons = (StackPanel)w.FindName("Buttons");
            bool owned = Win != null && Win.IsVisible;
            if (owned) { w.Owner = Win; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; w.ShowInTaskbar = false; }
            else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.MouseLeftButtonDown += (s, e) => { try { w.DragMove(); } catch { } };
            return w;
        }

        // текст со ссылками [текст](https://…): ссылка открывается в браузере
        TextBlock BoxText(string text)
        {
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 20 };
            text = Translate.T(text);
            int at = 0;
            foreach (Match m in Regex.Matches(text, @"\[([^\]]+)\]\((https://[^)\s]+)\)"))
            {
                if (m.Index > at) tb.Inlines.Add(new Run(text.Substring(at, m.Index - at)));
                string url = m.Groups[2].Value;
                var link = new Hyperlink(new Run(m.Groups[1].Value)) { Foreground = Theme.B("#3DDC97"), Cursor = Cursors.Hand };
                link.Click += (s, e) => { try { Process.Start(url); } catch (Exception ex) { Log.Err("link", ex); } };
                link.ToolTip = url;
                tb.Inlines.Add(link);
                at = m.Index + m.Length;
            }
            if (at < text.Length) tb.Inlines.Add(new Run(text.Substring(at)));
            return tb;
        }

        Button BoxButton(string text, bool accent)
        {
            var b = new Button { Content = Translate.T(text), MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
            b.Style = (Style)b.TryFindResource(accent ? "AccentBtn" : "Btn");
            return b;
        }

        // вопрос «да/нет»; true — нажали yes
        bool Ask(string title, string text, string yes = "Да", string no = "Нет", bool warn = false)
        {
            StackPanel body, btns;
            var w = BoxFrame(title, warn, out body, out btns);
            body.Children.Add(BoxText(text));
            bool res = false;
            var bNo = BoxButton(no, false); bNo.Style = (Style)w.FindResource("Btn"); bNo.IsCancel = true;
            var bYes = BoxButton(yes, true); bYes.Style = (Style)w.FindResource("AccentBtn"); bYes.IsDefault = true;
            bNo.Click += (s, e) => w.Close();
            bYes.Click += (s, e) => { res = true; w.Close(); };
            btns.Children.Add(bNo); btns.Children.Add(bYes);
            w.Loaded += (s, e) => bYes.Focus();
            w.ShowDialog();
            return res;
        }

        // сообщение с одной кнопкой
        void Inform(string title, string text, bool warn = false)
        {
            StackPanel body, btns;
            var w = BoxFrame(title, warn, out body, out btns);
            body.Children.Add(BoxText(text));
            var ok = BoxButton("Понятно", true); ok.Style = (Style)w.FindResource("AccentBtn"); ok.IsDefault = true; ok.IsCancel = true;
            ok.Click += (s, e) => w.Close();
            btns.Children.Add(ok);
            w.Loaded += (s, e) => ok.Focus();
            w.ShowDialog();
        }

        // окно хода работы без кнопок (скачивание и т. п.); текст меняется через возвращённый TextBlock
        Window Progress(string title, out TextBlock text)
        {
            StackPanel body, btns;
            var w = BoxFrame(title, false, out body, out btns);
            btns.Visibility = Visibility.Collapsed;
            text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5 };
            body.Children.Add(text);
            return w;
        }
    }
}

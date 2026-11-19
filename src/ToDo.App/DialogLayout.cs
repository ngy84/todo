using Microsoft.UI.Xaml;

namespace ToDo.App;

/// <summary>ダイアログの大きさを、小さいウィンドウ(最小 360 x 480 DIP)に収める(D-023)。</summary>
internal static class DialogLayout
{
    /// <summary>ダイアログの本文(スクロール領域)の最大の高さ。タイトル・ボタン・余白の分を除いた、ウィンドウの高さに収まる値にする。</summary>
    public static double MaxContentHeight(XamlRoot xamlRoot, double preferred) =>
        Math.Clamp(xamlRoot.Size.Height - 220, 160, preferred);
}

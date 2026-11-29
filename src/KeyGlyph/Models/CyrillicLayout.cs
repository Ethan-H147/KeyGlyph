using System.Collections.Generic;
using System.Windows.Input;

namespace KeyGlyph.Models;

internal static class CyrillicLayout
{
    // Russian ЙЦУКЕН letter positions on the US QWERTY reference keyboard.
    internal static readonly IReadOnlyList<(Key Key, char Letter, string Name)> Letters =
    [
        (Key.Oem3, 'ё', "Yo"),
        (Key.Q, 'й', "Short I"), (Key.W, 'ц', "Tse"), (Key.E, 'у', "U"), (Key.R, 'к', "Ka"),
        (Key.T, 'е', "Ye"), (Key.Y, 'н', "En"), (Key.U, 'г', "Ge"), (Key.I, 'ш', "Sha"),
        (Key.O, 'щ', "Shcha"), (Key.P, 'з', "Ze"), (Key.Oem4, 'х', "Kha"), (Key.Oem6, 'ъ', "Hard sign"),
        (Key.A, 'ф', "Ef"), (Key.S, 'ы', "Yery"), (Key.D, 'в', "Ve"), (Key.F, 'а', "A"),
        (Key.G, 'п', "Pe"), (Key.H, 'р', "Er"), (Key.J, 'о', "O"), (Key.K, 'л', "El"),
        (Key.L, 'д', "De"), (Key.Oem1, 'ж', "Zhe"), (Key.Oem7, 'э', "E"),
        (Key.Z, 'я', "Ya"), (Key.X, 'ч', "Che"), (Key.C, 'с', "Es"), (Key.V, 'м', "Em"),
        (Key.B, 'и', "I"), (Key.N, 'т', "Te"), (Key.M, 'ь', "Soft sign"),
        (Key.OemComma, 'б', "Be"), (Key.OemPeriod, 'ю', "Yu")
    ];
}

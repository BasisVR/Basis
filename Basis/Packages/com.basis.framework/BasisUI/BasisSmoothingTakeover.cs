namespace Basis.BasisUI
{
    /// <summary>
    /// The hands' amount and the shoulders have settings of their own that used to be shared with others. The first start
    /// copies what the player had, so nothing feels different; the old settings stay as they are for an older build.
    /// </summary>
    internal static class BasisSmoothingTakeover
    {
        internal delegate bool Reader(string key, out string value);
        internal delegate void Writer(string key, string value);
        internal static readonly (string From, string To)[] Keys =
        {
            ("fbiksmoothingstrength", "trackersmoothingamount"),
            ("fbiksmoothpresethands_v2", "fbiksmoothpresetshoulders"),
            ("fbiksmoothmincutoffhands", "fbiksmoothmincutoffshoulders"),
            ("fbiksmoothbetahands", "fbiksmoothbetashoulders"),
            ("fbiksmoothstrengthhands", "fbiksmoothstrengthshoulders"),
            ("fbiksmoothposhzhands", "fbiksmoothposhzshoulders"),
            ("fbiksmoothrothzhands", "fbiksmoothrothzshoulders"),
        };
        internal static void Apply(Reader read, Writer write)
        {
            for (int Index = 0; Index < Keys.Length; Index++)
            {
                if (!read(Keys[Index].To, out _) && read(Keys[Index].From, out string value))
                {
                    write(Keys[Index].To, value);
                }
            }
        }
    }
}

namespace ImageManager.Tools
{
    public static class StringArrayExtensions
    {
        public static bool StartsWith(
            this string[] source,
            string[] prefix,
            StringComparison comparer = StringComparison.CurrentCulture)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(prefix);

            if (prefix.Length > source.Length)
            {
                return false;
            }

            for (int i = 0; i < prefix.Length; i++)
            {
                if (!string.Equals(source[i], prefix[i], comparer))
                {
                    return false;
                }
            }
            return true;
        }
    }
}

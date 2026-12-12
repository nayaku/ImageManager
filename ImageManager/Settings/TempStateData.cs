namespace ImageManager.Settings
{
    public class TempStateData : PropertyChangedBase
    {
        public bool IsMigrating { get; set; }

        private static TempStateData? _default = null;
        public static TempStateData Default => _default
            ??= new TempStateData();
    }
}

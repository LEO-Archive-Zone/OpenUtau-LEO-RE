using System.Reflection;

namespace OpenUtau.App {
    /// <summary>OpenUtau-LEO's version as shown to users, e.g. "0.3.83 omega".</summary>
    public static class LeoVersion {
        /// <summary>The release name shown after the number.</summary>
        public const string Edition = "omega";

        /// <summary>The version number with three parts, e.g. "0.3.83".</summary>
        public static string Number => Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";

        public static string Display => $"{Number} {Edition}";
    }
}

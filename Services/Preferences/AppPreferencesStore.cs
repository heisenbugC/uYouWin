using System;
using System.IO;
using Newtonsoft.Json;
using uYouWin.Models;
using uYouWin.Services.Storage;
using uYouWin.Services.Localization;

namespace uYouWin.Services.Preferences
{
    /// <summary>
    /// Loads and persists <see cref="AppPreferences"/> to the Data folder.
    /// </summary>
    internal static class AppPreferencesStore
    {
        private static readonly object SyncRoot = new object();
        private static string FilePath
        {
            get
            {
                return DataPathProvider.GetFilePath(
                    "app-preferences.json");
            }
        }

        public static AppPreferences Load()
        {
            lock (SyncRoot) return LoadCore();
        }

        private static AppPreferences LoadCore()
        {
            try
            {
                if (!File.Exists(FilePath))
                    return new AppPreferences();

                string json = File.ReadAllText(FilePath);

                AppPreferences preferences =
                    JsonConvert.DeserializeObject<AppPreferences>(json);

                preferences = preferences ?? new AppPreferences();
                preferences.AppLanguage = LocalizationService.NormalizeLanguage(preferences.AppLanguage);
                return preferences;
            }
            catch
            {
                return new AppPreferences();
            }
        }

        public static void Save(AppPreferences preferences)
        {
            if (preferences == null)
                throw new ArgumentNullException(nameof(preferences));

            lock (SyncRoot) SaveCore(preferences);
        }

        public static void SaveLanguage(string language)
        {
            lock (SyncRoot)
            {
                AppPreferences preferences = LoadCore();
                preferences.AppLanguage = LocalizationService.NormalizeLanguage(language);
                SaveCore(preferences);
            }
        }

        public static void SaveRecommendationRegion(string region)
        {
            lock (SyncRoot)
            {
                AppPreferences preferences = LoadCore();
                preferences.RecommendationRegion = region ?? string.Empty;
                SaveCore(preferences);
            }
        }

        private static void SaveCore(AppPreferences preferences)
        {
            preferences.AppLanguage = LocalizationService.NormalizeLanguage(preferences.AppLanguage);

            string filePath = FilePath;

            string directory = Path.GetDirectoryName(filePath);

            if (!string.IsNullOrEmpty(directory) &&
                !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonConvert.SerializeObject(
                preferences,
                Formatting.Indented);

            string temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, json);
                if (File.Exists(filePath))
                    File.Replace(temporaryPath, filePath, null);
                else
                    File.Move(temporaryPath, filePath);
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }
    }
}

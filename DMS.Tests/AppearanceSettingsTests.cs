using DMS.Services;
using DMS.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DMS.Tests;

public sealed class AppearanceSettingsTests
{
    [Theory]
    [InlineData(null, "default")]
    [InlineData("small", "small")]
    [InlineData("default", "default")]
    [InlineData("large", "large")]
    [InlineData("extra-large", "extra-large")]
    [InlineData("unexpected", "default")]
    public void AppFontSizeDefaultsAndNormalizesUnsupportedValues(string? value, string expected)
    {
        Assert.Equal(expected, AppFontSize.Normalize(value));
    }

    [Theory]
    [InlineData("small", 12d / 14d)]
    [InlineData("default", 1d)]
    [InlineData("large", 16d / 14d)]
    [InlineData("extra-large", 18d / 14d)]
    public void AppFontSizePresetUsesExpectedRelativeScale(string value, double expected)
    {
        Assert.Equal(expected, AppFontSize.Scale(value), precision: 8);
    }

    [Theory]
    [InlineData("default", "default", false)]
    [InlineData("small", "small", false)]
    [InlineData("large", "default", true)]
    [InlineData("unexpected", "default", false)]
    public void AppFontSizeOnlyChangesWhenSelectionDiffers(string selected, string current, bool expected)
    {
        Assert.Equal(expected, AppFontSize.HasChanged(selected, current));
    }

    [Fact]
    public async Task MissingFontSizeDefaultsToDefault()
    {
        var folder = Path.Combine(Path.GetTempPath(), "DMS.Appearance.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var database = new DatabaseService(NullLogger<DatabaseService>.Instance, Path.Combine(folder, "settings.db"));
            Assert.Equal("default", (await database.GetSettingsAsync())!.FontSize);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Theory]
    [InlineData("small")]
    [InlineData("default")]
    [InlineData("large")]
    [InlineData("extra-large")]
    public async Task FontSizePresetPersistsAndRestores(string fontSize)
    {
        var folder = Path.Combine(Path.GetTempPath(), "DMS.Appearance.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "settings.db");
        try
        {
            using var database = new DatabaseService(NullLogger<DatabaseService>.Instance, path);
            var settings = (await database.GetSettingsAsync())!;
            settings.FontSize = fontSize;
            await database.SaveSettingsAsync(settings);

            Assert.Equal(fontSize, (await database.GetSettingsAsync())!.FontSize);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task InvalidStoredFontSizeFallsBackToDefault()
    {
        var folder = Path.Combine(Path.GetTempPath(), "DMS.Appearance.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "settings.db");
        try
        {
            using var database = new DatabaseService(NullLogger<DatabaseService>.Instance, path);
            await database.InitializeAsync();
            using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = "INSERT OR REPLACE INTO settings (key, value) VALUES ('app_font_size', 'unexpected')";
                await command.ExecuteNonQueryAsync();
            }

            Assert.Equal("default", (await database.GetSettingsAsync())!.FontSize);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task UnsupportedFontSizeSavePersistsDefault()
    {
        var folder = Path.Combine(Path.GetTempPath(), "DMS.Appearance.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "settings.db");
        try
        {
            using var database = new DatabaseService(NullLogger<DatabaseService>.Instance, path);
            var settings = (await database.GetSettingsAsync())!;
            settings.FontSize = "unexpected";
            await database.SaveSettingsAsync(settings);

            Assert.Equal("default", (await database.GetSettingsAsync())!.FontSize);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public async Task LegacyDefaultThemeLoadsAsLightAndPreservesAccent()
    {
        var folder = Path.Combine(Path.GetTempPath(), "DMS.Appearance.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "settings.db");
        try
        {
            using var database = new DatabaseService(NullLogger<DatabaseService>.Instance, path);
            await database.InitializeAsync();
            using (var connection = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = "INSERT OR REPLACE INTO settings (key, value) VALUES ('theme', 'default'), ('accent_color', 'purple')";
                await command.ExecuteNonQueryAsync();
            }

            var settings = await database.GetSettingsAsync();
            Assert.NotNull(settings);
            Assert.Equal("light", settings.Theme);
            Assert.Equal("purple", settings.AccentColor);
            await database.SaveSettingsAsync(settings);
            Assert.Equal("light", (await database.GetSettingsAsync())!.Theme);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
    [Fact]
    public async Task LogRetentionSettingPersistsAndInvalidValuesFallBack()
    {
        var folder = Path.Combine(Path.GetTempPath(), "DMS.Settings.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "settings.db");
        try
        {
            using var database = new DatabaseService(NullLogger<DatabaseService>.Instance, path);
            var settings = (await database.GetSettingsAsync())!;
            Assert.Equal(30, settings.LogRetentionDays);
            settings.LogRetentionDays = 180;
            await database.SaveSettingsAsync(settings);
            Assert.Equal(180, (await database.GetSettingsAsync())!.LogRetentionDays);
            settings.LogRetentionDays = 999;
            await database.SaveSettingsAsync(settings);
            Assert.Equal(30, (await database.GetSettingsAsync())!.LogRetentionDays);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}

using BudTune.Audio.Model;
using BudTune.Audio.Profiles;
using BudTune.Protocol.Features;

namespace BudTune.Audio.Tests.Profiles;

public sealed class ProfileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("budtune-profiles-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static SoundProfile Sample() => SoundProfile.Default("Mine") with
    {
        Bands = [new EqBand(FilterType.Peak, 100, 4, 0.7), new EqBand(FilterType.HighShelf, 9000, -2, 0.71, Enabled: false)],
        Correction = new CorrectionSettings(true, "harman-ie-2019", 0.6),
        Widening = new WideningSettings(true, 1.4, RoomSize.Small, 0.2),
        Buds = new BudSettings(NoiseMode.AncHigh, 2, GameMode: true),
    };

    [Fact]
    public void SaveLoad_RoundTrip()
    {
        var store = new ProfileStore(_dir);
        var saved = new[] { Sample(), SoundProfile.Default("Second") };
        store.Save(saved);

        var loaded = store.Load(out var warning);

        Assert.Null(warning);
        Assert.Equal(2, loaded.Count);
        Assert.Equal(saved[0] with { Bands = [] }, loaded[0] with { Bands = [] });
        Assert.Equal(saved[0].Bands, loaded[0].Bands);
        Assert.Equal("Second", loaded[1].Name);
    }

    [Fact]
    public void Load_NoFile_ReturnsBuiltIns()
    {
        var loaded = new ProfileStore(_dir).Load(out var warning);
        Assert.Null(warning);
        Assert.Equal(BuiltInProfiles.All.Select(p => p.Name), loaded.Select(p => p.Name));
    }

    [Fact]
    public void ProfileStore_MissingSection_IsRepaired()
    {
        // Valid JSON, but hand-edited: no Surround, Widening null, no Dynamics.
        File.WriteAllText(Path.Combine(_dir, "profiles.json"),
            """{ "Version": 1, "Profiles": [ { "Name": "Mine", "Bands": [], "AutoPreamp": true, "Widening": null } ] }""");
        var loaded = new ProfileStore(_dir).Load(out _);

        var p = Assert.Single(loaded);
        Assert.Equal("Mine", p.Name);
        var d = SoundProfile.Default("Mine");
        Assert.Equal(d.Surround, p.Surround);
        Assert.Equal(d.Widening, p.Widening);
        Assert.Equal(d.Dynamics, p.Dynamics);
        Assert.Equal(d.Correction, p.Correction);
    }

    [Fact]
    public void ProfileStore_UnreadableFile_FallsBackWithWarning()
    {
        var path = Path.Combine(_dir, "profiles.json");
        new ProfileStore(_dir).Save([Sample()]);
        using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);

        var loaded = new ProfileStore(_dir).Load(out var warning);

        Assert.Equal(BuiltInProfiles.All.Select(x => x.Name), loaded.Select(x => x.Name));
        Assert.NotNull(warning);
    }

    [Fact]
    public void Import_MissingSections_AreRepaired()
    {
        var path = Path.Combine(_dir, "shared.json");
        File.WriteAllText(path, """{ "Name": "Shared", "Bands": [], "AutoPreamp": true }""");
        var p = new ProfileStore(_dir).Import(path);
        Assert.NotNull(p.Surround);
        Assert.NotNull(p.Loudness);
    }

    [Fact]
    public void ProfileStore_CorruptFile_FallsBackAndKeepsBackup()
    {
        File.WriteAllText(Path.Combine(_dir, "profiles.json"), "{ not json");
        var loaded = new ProfileStore(_dir).Load(out var warning);

        Assert.Equal(BuiltInProfiles.All.Select(p => p.Name), loaded.Select(p => p.Name));
        Assert.NotNull(warning);
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(_dir, "profiles.json.bad")));
    }

    [Fact]
    public void Import_AutoEqParametric()
    {
        var path = Path.Combine(_dir, "realme Buds Air 5 ParametricEQ.txt");
        File.WriteAllText(path, "Preamp: -6.2 dB\nFilter 1: ON PK Fc 100 Hz Gain 4.0 dB Q 0.70\n");

        var p = new ProfileStore(_dir).Import(path);

        var band = Assert.Single(p.Bands);
        Assert.Equal(new EqBand(FilterType.Peak, 100, 4.0, 0.70), band);
        Assert.Equal("realme Buds Air 5 ParametricEQ", p.Name);
        Assert.True(p.AutoPreamp); // our auto preamp also covers correction and bass, so it is never less safe
    }

    [Fact]
    public void Import_AutoEqParametric_AllFilterKindsAndOffFilters()
    {
        var path = Path.Combine(_dir, "eq.txt");
        File.WriteAllText(path, string.Join("\r\n",
            "Preamp: -3 dB",
            "Filter 1: ON LSC Fc 105 Hz Gain 5.5 dB Q 0.71",
            "Filter 2: ON HS Fc 10000 Hz Gain -2 dB Q 0.7",
            "Filter 3: OFF PK Fc 3000 Hz Gain 2 dB Q 2",
            "Filter 4: ON HPQ Fc 20 Hz Q 0.7",
            "Filter 5: ON NO Fc 6000 Hz Q 5"));

        var bands = new ProfileStore(_dir).Import(path).Bands;

        Assert.Equal(
        [
            new EqBand(FilterType.LowShelf, 105, 5.5, 0.71),
            new EqBand(FilterType.HighShelf, 10000, -2, 0.7),
            new EqBand(FilterType.Peak, 3000, 2, 2, Enabled: false),
            new EqBand(FilterType.HighPass, 20, 0, 0.7),
            new EqBand(FilterType.Notch, 6000, 0, 5),
        ], bands);
    }

    [Fact]
    public void ExportImport_OwnJson_RoundTrip()
    {
        var store = new ProfileStore(_dir);
        var path = Path.Combine(_dir, "mine.budtune.json");
        store.Export(Sample(), path);
        var back = store.Import(path);
        Assert.Equal(Sample().Bands, back.Bands);
        Assert.Equal(Sample().Buds, back.Buds);
    }

    [Fact]
    public void Import_Garbage_Throws()
    {
        var path = Path.Combine(_dir, "x.txt");
        File.WriteAllText(path, "hello");
        Assert.Throws<FormatException>(() => new ProfileStore(_dir).Import(path));
    }

    [Fact]
    public void AppRules_MatchIgnoresCaseAndExe()
    {
        var rules = new[] { new AppRule("VALORANT-Win64-Shipping.exe", "Gaming"), new AppRule("vlc", "Movies") };
        Assert.Equal("Gaming", AppRules.Match(rules, "valorant-win64-shipping"));
        Assert.Equal("Movies", AppRules.Match(rules, "VLC.EXE"));
        Assert.Null(AppRules.Match(rules, "notepad"));
    }

    [Fact]
    public void BuiltIns_AreMusicGamingMoviesCalls()
    {
        Assert.Equal(["Music", "Gaming", "Movies", "Calls"], BuiltInProfiles.All.Select(p => p.Name));
        var music = BuiltInProfiles.All[0];
        Assert.True(music.Correction.Enabled);
        Assert.Equal(new BassSettings(true, 3), music.Bass);
        Assert.True(BuiltInProfiles.All[1].Surround.Enabled);
        Assert.Equal(true, BuiltInProfiles.All[1].Buds?.GameMode);
        Assert.True(BuiltInProfiles.All[2].Loudness.Enabled);
        Assert.Equal(1.3, BuiltInProfiles.All[2].Widening.Width);
        Assert.Equal(RoomSize.Medium, BuiltInProfiles.All[2].Widening.Room);
        Assert.True(BuiltInProfiles.All[3].Bypass);
    }
}

// File: CompositionRoot.cs
// Description: Registers every service the desktop app needs. Shared by Program.cs and the headless UI tests, so tests exercise the real object graph.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-12-28
// Last edit date: 2026-12-28
// Version: 1.0.1

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.AIEngine;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Desktop.ViewModels;
using SymphoniaLegato.GitIntegration;
using SymphoniaLegato.ImportExport;
using SymphoniaLegato.LayoutEngine;
using SymphoniaLegato.PdfEngine;
using SymphoniaLegato.PlaybackEngine;
using SymphoniaLegato.PluginEngine;

namespace SymphoniaLegato.Desktop.Services;

/// <summary>Builds the application's dependency-injection container.</summary>
public static class CompositionRoot
{
    /// <summary>Registers all services. <paramref name="configure"/> runs last and may
    /// override registrations (e.g. a silent playback engine in tests).</summary>
    public static IServiceProvider BuildServices(Action<IServiceCollection>? configure = null)
    {
        var sc = new ServiceCollection();

        sc.AddLogging(b => b.AddDebug().SetMinimumLevel(LogLevel.Debug));

        // ── Settings ──────────────────────────────────────────────────
        sc.AddSingleton<AppSettingsService>();

        // ── Playback ──────────────────────────────────────────────────
        sc.AddSingleton<ScoreToMidiConverter>();
        sc.AddSingleton<MidiPlaybackEngine>();
        sc.AddSingleton<IPlaybackEngine>(sp => sp.GetRequiredService<MidiPlaybackEngine>());

        // ── Layout ────────────────────────────────────────────────────
        sc.AddSingleton<ILayoutEngine, SymphoniaLegato.LayoutEngine.LayoutEngine>();

        // ── Import / Export ───────────────────────────────────────────
        sc.AddSingleton<MusicXmlImporter>();
        sc.AddSingleton<MusicXmlExporter>();
        sc.AddSingleton<MidiImporter>();
        sc.AddSingleton<IMusicGlyphs>(SymphoniaLegato.Rendering.LelandGlyphs.Instance);
        sc.AddSingleton<ScoreSvgExporter>();
        sc.AddSingleton<EnScoreRepository>();
        sc.AddSingleton<IScoreRepository>(sp => sp.GetRequiredService<EnScoreRepository>());

        // ── PDF / PNG ─────────────────────────────────────────────────
        sc.AddSingleton<ScorePdfExporter>();
        sc.AddSingleton<ScorePngExporter>();

        // ── Metronome + Cloud Sync ────────────────────────────────────
        sc.AddSingleton<MetronomeEngine>();
        sc.AddSingleton<ScoreSyncService>();

        // ── Plugin host ───────────────────────────────────────────────
        sc.AddSingleton<PluginHost>();

        // ── Git integration ───────────────────────────────────────────
        sc.AddSingleton<ScoreVersionControl>();

        // ── AI engine ─────────────────────────────────────────────────
        sc.AddSingleton<ClaudeAIEngine>();
        sc.AddSingleton<IAIEngine>(sp => sp.GetRequiredService<ClaudeAIEngine>());

        // ── ViewModels ────────────────────────────────────────────────
        sc.AddSingleton<AboutViewModel>();
        sc.AddSingleton<ShortcutsViewModel>();
        sc.AddSingleton<ScorePropertiesViewModel>();
        sc.AddSingleton<GitHistoryViewModel>();
        sc.AddSingleton<PluginManagerViewModel>();
        sc.AddSingleton<MidiSettingsViewModel>();
        sc.AddSingleton<SyncSettingsViewModel>();
        sc.AddSingleton<MetronomeViewModel>();
        sc.AddSingleton<AIAssistantViewModel>();
        sc.AddTransient<MainWindowViewModel>();
        sc.AddTransient<ScoreEditorViewModel>();
        sc.AddTransient<PlaybackViewModel>();
        sc.AddTransient<MixerViewModel>();
        sc.AddTransient<PianoKeyboardViewModel>();

        // Last registration wins, so tests can swap out hardware-bound services.
        configure?.Invoke(sc);
        return sc.BuildServiceProvider();
    }
}

// File: EnScoreFormat.cs
// Description: Reads/writes the native .enscore format — a ZIP container with embedded MusicXML, JSON metadata, and assets.
// Author: Jose-Jorge HERNANDEZ
// Company: N/A (personal open-source project, MIT licensed)
// Date: 2026-06-01
// Last edit date: 2026-12-28
// Version: 2.0.0

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SymphoniaLegato.Core.Interfaces;
using SymphoniaLegato.Core.Models;

namespace SymphoniaLegato.ImportExport;

/// <summary>
/// Reads and writes the .enscore file format — a ZIP container with:
///   score.xml   (MusicXML)
///   project.json (metadata + settings)
///   audio/      (audio references)
///   assets/     (images, etc.)
/// </summary>
public sealed class EnScoreRepository : IScoreRepository
{
    private readonly MusicXmlImporter _xmlImporter;
    private readonly MusicXmlExporter _xmlExporter;
    private readonly MidiImporter? _midiImporter;
    private readonly ILogger<EnScoreRepository> _logger;

    public EnScoreRepository(
        MusicXmlImporter xmlImporter,
        MusicXmlExporter xmlExporter,
        ILogger<EnScoreRepository> logger,
        MidiImporter? midiImporter = null)
    {
        _midiImporter = midiImporter;
        _xmlImporter = xmlImporter;
        _xmlExporter = xmlExporter;
        _logger = logger;
    }

    public async Task<Score?> LoadAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath)) return null;

        // Open also accepts the formats this app imports, not just its own.
        IScoreImporter? importer = new IScoreImporter?[] { _xmlImporter, _midiImporter }.FirstOrDefault(i =>
            i?.FileExtensions.Contains(Path.GetExtension(filePath).ToLowerInvariant()) == true);
        if (importer is not null)
        {
            var imported = await importer.ImportAsync(filePath, ct);
            if (importer is MidiImporter) imported.Title = Path.GetFileNameWithoutExtension(filePath);
            return imported;
        }

        using var zip = ZipFile.OpenRead(filePath);

        // Read project metadata
        ProjectJson? meta = null;
        var metaEntry = zip.GetEntry("project.json");
        if (metaEntry is not null)
        {
            await using var metaStream = metaEntry.Open();
            meta = await JsonSerializer.DeserializeAsync<ProjectJson>(metaStream, cancellationToken: ct);
        }

        // Read score XML
        var xmlEntry = zip.GetEntry("score.xml")
            ?? throw new InvalidDataException("Missing score.xml in .enscore file");

        Score score;
        await using (var xmlStream = xmlEntry.Open())
        {
            // Buffer because ZipArchiveEntry stream doesn't support seeking
            using var buf = new MemoryStream();
            await xmlStream.CopyToAsync(buf, ct);
            buf.Position = 0;
            score = await _xmlImporter.ImportFromStreamAsync(buf, ct);
        }

        // Merge metadata
        meta?.ApplyTo(score);

        _logger.LogInformation("Loaded .enscore: {Path}", filePath);
        return score;
    }

    public async Task SaveAsync(Score score, string filePath, CancellationToken ct = default)
    {
        var tmpPath = filePath + ".tmp";
        // FileMode.Create also replaces a leftover from an interrupted save, which used to
        // make every later save of that score fail.
        await using (var file = new FileStream(tmpPath, FileMode.Create))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
        {
            // Write score.xml
            var xmlEntry = zip.CreateEntry("score.xml", CompressionLevel.Optimal);
            await using (var xmlStream = xmlEntry.Open())
                await _xmlExporter.ExportToStreamAsync(score, xmlStream, null, ct);

            // Write project.json
            var meta = ProjectJson.From(score);
            var jsonEntry = zip.CreateEntry("project.json", CompressionLevel.Optimal);
            await using (var jsonStream = jsonEntry.Open())
                await JsonSerializer.SerializeAsync(jsonStream, meta,
                    new JsonSerializerOptions { WriteIndented = true }, ct);

            // Placeholder directories
            zip.CreateEntry("audio/");
            zip.CreateEntry("assets/");
        }

        // Atomic replace
        File.Move(tmpPath, filePath, overwrite: true);
        _logger.LogInformation("Saved .enscore: {Path}", filePath);
    }

    public async Task<IReadOnlyList<ScoreMetadata>> GetRecentAsync(int count = 10, CancellationToken ct = default)
    {
        // Stored in app data; simple JSON list
        string recentPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SymphoniaLegato", "recent.json");

        if (!File.Exists(recentPath)) return [];

        await using var stream = File.OpenRead(recentPath);
        var list = await JsonSerializer.DeserializeAsync<List<ScoreMetadata>>(stream, cancellationToken: ct)
                   ?? [];
        return list.Take(count).ToList();
    }

    public Task<bool> ExistsAsync(string filePath, CancellationToken ct = default) =>
        Task.FromResult(File.Exists(filePath));

    /// <summary>What MusicXML has no place for. Every member is optional, so files written
    /// by older versions still load.</summary>
    private sealed class ProjectJson
    {
        public string? Title { get; set; }
        public string? Subtitle { get; set; }
        public string? Composer { get; set; }
        public string? Lyricist { get; set; }
        public string? Arranger { get; set; }
        public string? Copyright { get; set; }
        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime ModifiedAt { get; set; }
        public string? FormatVersion { get; set; }
        public int InitialTempo { get; set; }
        public string? PageSize { get; set; }
        public double? PageWidthMm { get; set; }
        public double? PageHeightMm { get; set; }
        public List<StaffJson>? Staves { get; set; }
        public List<AnnotationJson>? Annotations { get; set; }

        public static ProjectJson From(Score score) => new()
        {
            Title = score.Title, Subtitle = score.Subtitle, Composer = score.Composer, Lyricist = score.Lyricist,
            Arranger = score.Arranger, Copyright = score.Copyright, Notes = score.Notes,
            CreatedAt = score.CreatedAt, ModifiedAt = DateTime.UtcNow, FormatVersion = score.FormatVersion,
            InitialTempo = score.InitialTempo,
            PageSize = score.PageSize.ToString(), PageWidthMm = score.PageWidthMm, PageHeightMm = score.PageHeightMm,
            Staves = score.Parts.SelectMany(p => p.Staves).Select(s => new StaffJson
            {
                Volume = s.Volume, Pan = s.Pan, IsMuted = s.IsMuted, IsSolo = s.IsSolo,
                Instrument = s.Instrument.Name, ShortName = s.Instrument.ShortName, MidiProgram = s.Instrument.MidiProgram
            }).ToList(),
            Annotations = score.Annotations.Select(a => new AnnotationJson
            {
                PageNumber = a.PageNumber,
                Strokes = a.Strokes.Select(k => new StrokeJson
                {
                    Color = k.Color, Thickness = k.Thickness, Points = k.Points.Select(p => new[] { p.X, p.Y }).ToList()
                }).ToList()
            }).ToList()
        };

        public void ApplyTo(Score score)
        {
            score.Title     = Title     ?? score.Title;
            score.Subtitle  = Subtitle  ?? score.Subtitle;
            score.Composer  = Composer  ?? score.Composer;
            score.Lyricist  = Lyricist  ?? score.Lyricist;
            score.Arranger  = Arranger  ?? score.Arranger;
            score.Copyright = Copyright ?? score.Copyright;
            score.Notes     = Notes     ?? score.Notes;
            if (CreatedAt  != default) score.CreatedAt  = CreatedAt;
            if (ModifiedAt != default) score.ModifiedAt = ModifiedAt;
            if (InitialTempo > 0) score.InitialTempo = InitialTempo;
            if (Enum.TryParse(PageSize, out PageSize size)) score.SetPageSize(size);
            if (PageWidthMm  is > 0) score.PageWidthMm  = PageWidthMm.Value;
            if (PageHeightMm is > 0) score.PageHeightMm = PageHeightMm.Value;

            // Matched by position: ids are not part of MusicXML.
            foreach (var (staff, saved) in score.Parts.SelectMany(p => p.Staves).Zip(Staves ?? []))
            {
                staff.Volume  = Math.Clamp(saved.Volume, 0, 127);
                staff.Pan     = Math.Clamp(saved.Pan, 0, 127);
                staff.IsMuted = saved.IsMuted;
                staff.IsSolo  = saved.IsSolo;
                staff.Instrument.Name        = saved.Instrument ?? staff.Instrument.Name;
                staff.Instrument.ShortName   = saved.ShortName  ?? staff.Instrument.ShortName;
                staff.Instrument.MidiProgram = Math.Clamp(saved.MidiProgram, 0, 127);
            }

            foreach (var page in Annotations ?? [])
                foreach (var stroke in page.Strokes)
                    score.GetOrCreateAnnotation(page.PageNumber).AddStroke(new AnnotationStroke
                    {
                        Color = stroke.Color, Thickness = stroke.Thickness,
                        Points = stroke.Points.Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToList()
                    });
        }
    }

    private sealed class StaffJson
    {
        public int Volume { get; set; } = 100;
        public int Pan { get; set; } = 64;
        public bool IsMuted { get; set; }
        public bool IsSolo { get; set; }
        public string? Instrument { get; set; }
        public string? ShortName { get; set; }
        public int MidiProgram { get; set; }
    }

    private sealed class AnnotationJson
    {
        public int PageNumber { get; set; } = 1;
        public List<StrokeJson> Strokes { get; set; } = [];
    }

    private sealed class StrokeJson
    {
        public string Color { get; set; } = "#FF4444";
        public double Thickness { get; set; } = 2;
        public List<double[]> Points { get; set; } = [];
    }
}

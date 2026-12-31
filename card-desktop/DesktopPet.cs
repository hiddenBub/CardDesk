using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CardDesk;

/// <summary>
/// A local-only resident desktop companion. It never sends model requests,
/// never mutates DSH sessions, and renders from the installed whale-girl
/// sheet assets when present.
/// </summary>
public sealed class DesktopPetService : IDisposable
{
    public const string AppKey = "desktop-pet";
    public const string PetTitle = "鲸鱼娘";
    public const string PetSubtitle = "DeepSeek 本地桌面宠物";

    private readonly Dictionary<string, StateSheet> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource> _peekImages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _stateLog = new();
    private DateTime _lastVisualTickUtc = DateTime.MinValue;
    private string _activeState = "idle";
    private int _lastDisplayedFrame = -1;
    private string? _sourceDirectory;
    private bool _disposed;

    public bool IsAvailable { get; private set; }
    public ImageSource? Icon { get; private set; }
    public string SourceLabel { get; private set; } = "内置回退";
    public string ActiveState => _activeState;
    public int FrameIndex { get; private set; }
    public bool IsSpeaking { get; private set; }
    public string LastStateLog => string.Join(" > ", _stateLog);
    public event Action? Changed;

    public DesktopPetService()
    {
        LoadAssets();
    }

    /// <summary>Reloads sprites and peek art from the configured providers.</summary>
    public void Reload(string? customAssetsDirectory, string? customPeekDirectory)
    {
        if (_disposed) return;
        _peekImages.Clear();
        LoadAssets(customAssetsDirectory);
        LoadPeeks(customPeekDirectory);
    }

    public void LoadAssets(string? customDirectory = null)
    {
        if (_disposed) return;
        var configured = (customDirectory ?? "").Trim();
        if (configured.Length > 0 && !PetProviders.IsUsableAssetRoot(configured))
        {
            AppLog.Warn("DesktopPet: 自定义素材目录不可用，回退默认: " + configured);
        }
        var roots = PetProviders.BuildAssetRoots(
            configured,
            DefaultDshAssetRoot(),
            Path.Combine(AppContext.BaseDirectory, "pet-assets"));
        foreach (var root in roots)
        {
            if (!PetProviders.IsUsableAssetRoot(root.Directory)) continue;
            var loaded = new Dictionary<string, StateSheet>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(root.Directory, "*.png"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                try
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri(file, UriKind.Absolute);
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    var frames = Math.Max(1, bitmap.PixelWidth / 256);
                    var frameWidth = Math.Max(1, Math.Min(256, bitmap.PixelWidth));
                    var frameHeight = Math.Max(1, Math.Min(256, bitmap.PixelHeight));
                    var frameImages = new ImageSource[frames];
                    for (var frameIndex = 0; frameIndex < frames; frameIndex++)
                    {
                        var cropped = new CroppedBitmap(bitmap, new Int32Rect(frameIndex * 256, 0, frameWidth, frameHeight));
                        cropped.Freeze();
                        frameImages[frameIndex] = cropped;
                    }
                    loaded[name.ToLowerInvariant()] = new StateSheet(bitmap, frames, frameImages);
                }
                catch { }
            }
            if (loaded.ContainsKey("idle"))
            {
                _states.Clear();
                foreach (var pair in loaded)
                {
                    _states[pair.Key] = pair.Value;
                }
                _sourceDirectory = root.Directory;
                IsAvailable = true;
                SourceLabel = Loc.T(root.Label);
                Icon = _states["idle"].Bitmap;
                return;
            }
        }
        _states.Clear();
        IsAvailable = false;
        SourceLabel = PetProviders.FallbackLabel;
        Icon = null;
    }

    private static string DefaultDshAssetRoot()
    {
        var dshHome = Environment.GetEnvironmentVariable("DSH_HOME");
        if (string.IsNullOrWhiteSpace(dshHome))
        {
            dshHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
        }
        return Path.Combine(dshHome, "profiles", "desktop", "node_modules", "whale-girl", "lib", "assets", "characters", "whale-girl");
    }

    public void Update(DateTime nowUtc, string dshStatus, bool petCardSelected, bool petCardVisible, int visibleHighlightSlot)
    {
        if (_disposed) return;
        var desired = DeriveState(dshStatus, petCardSelected, nowUtc, out var speaking);
        if (!string.Equals(desired, _activeState, StringComparison.OrdinalIgnoreCase))
        {
            _activeState = desired;
            FrameIndex = 0;
            _lastVisualTickUtc = DateTime.MinValue;
            _stateLog.Enqueue(desired);
            while (_stateLog.Count > 8) _stateLog.Dequeue();
            Changed?.Invoke();
        }
        IsSpeaking = speaking;
        var fps = desired switch
        {
            "walk" => 6,
            "celebrate" => 4,
            "think" => 2,
            "sleep" => 1,
            _ => 2,
        };
        if (_lastVisualTickUtc == DateTime.MinValue || (nowUtc - _lastVisualTickUtc).TotalMilliseconds >= 1000.0 / fps)
        {
            _lastVisualTickUtc = nowUtc;
            var sheet = _states.TryGetValue(desired, out var found) ? found : null;
            var frames = sheet?.Frames ?? 3;
            var next = (FrameIndex + 1) % Math.Max(1, frames);
            if (next != FrameIndex || _lastDisplayedFrame < 0)
            {
                FrameIndex = next;
                _lastDisplayedFrame = next;
                Changed?.Invoke();
            }
        }
    }

    public bool DrawSprite(DrawingContext dc, Rect target, bool forceWalk)
    {
        if (_disposed) return false;
        var name = forceWalk && _states.ContainsKey("walk") ? "walk" : _activeState;
        if (!_states.TryGetValue(name, out var sheet)) return false;
        var frame = Math.Clamp(FrameIndex, 0, Math.Max(0, sheet.Frames - 1));
        dc.DrawImage(sheet.FrameImages[frame], new Rect(target.Left, target.Top, target.Width, target.Height));
        return true;
    }

    private void LoadPeeks(string? customDirectory)
    {
        if (_disposed) return;
        var configured = (customDirectory ?? "").Trim();
        var bundledClean = Path.Combine(AppContext.BaseDirectory, "pet-assets", "clean");
        var userDownloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "desktoppet");
        List<string> roots;
        if (configured.Length > 0)
        {
            if (PetProviders.IsUsablePeekRoot(configured))
            {
                roots = PetProviders.BuildPeekRoots(configured, bundledClean, userDownloads);
            }
            else
            {
                AppLog.Warn("DesktopPet: 自定义偷看图目录不可用，回退默认: " + configured);
                roots = PetProviders.BuildPeekRoots(null, bundledClean, userDownloads);
            }
        }
        else
        {
            roots = PetProviders.BuildPeekRoots(null, bundledClean, userDownloads);
        }
        foreach (var root in roots)
        {
            foreach (var side in PetProviders.PeekSides)
            {
                if (_peekImages.ContainsKey(side)) continue;
                var path = Path.Combine(root, side + ".png");
                if (!File.Exists(path)) continue;
                try
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.UriSource = new Uri(path, UriKind.Absolute);
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.EndInit();
                    image.Freeze();
                    _peekImages[side] = image;
                }
                catch { }
            }
        }
        if (_peekImages.Count > 0) SourceLabel += Loc.T(" + 自定义偷看图");
    }

    public ImageSource? PeekImage(PetPeekSide side)
    {
        // The user swaps the file labels: C1 uses its right-border-left.png and
        // C3 uses its left-border-right.png. Keep the geometry semantic and
        // cross-map the filenames here.
        var key = side switch
        {
            PetPeekSide.Left => "right",
            PetPeekSide.Right => "left",
            PetPeekSide.Top => "top",
            PetPeekSide.Bottom => "bottom",
            _ => "",
        };
        return key.Length > 0 && _peekImages.TryGetValue(key, out var image) ? image : null;
    }

    /// <summary>One current sprite frame for the narrow click-through peek overlay.</summary>
    public ImageSource? FrameImage(string state, out int frames)
    {
        frames = 0;
        if (_disposed) return null;
        if (!_states.TryGetValue(state, out var sheet)) return null;
        frames = sheet.Frames;
        var frame = Math.Clamp(FrameIndex, 0, Math.Max(0, sheet.Frames - 1));
        return sheet.FrameImages[frame];
    }

    private static string DeriveState(string status, bool petCardSelected, DateTime nowUtc, out bool speaking)
    {
        speaking = false;
        var normalized = (status ?? "").Trim();
        if (normalized.Contains("工作中", StringComparison.Ordinal)) { speaking = true; return "think"; }
        if (normalized.Contains("等待授权", StringComparison.Ordinal)) return "wait";
        if (!petCardSelected)
        {
            // When another card is highlighted only peeking is shown; walk is
            // chosen by the compositor while a route transition is in flight.
            return "walk";
        }
        if (nowUtc.Second % 32 is >= 24 and < 29) speaking = true;
        return speaking ? "welcome" : "idle";
    }

    private sealed record StateSheet(BitmapImage Bitmap, int Frames, ImageSource[] FrameImages);
    public void Dispose() { _disposed = true; _states.Clear(); _peekImages.Clear(); }
}

public readonly record struct PetRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
    public static PetRect FromRect(Rect rect) => new(rect.Left, rect.Top, rect.Width, rect.Height);
}

public enum PetPeekSide { Inside, Left, Right, Top, Bottom }

public readonly record struct PetPlacement(
    bool Visible,
    bool Animating,
    int CardIndex,
    int CardColumn,
    PetPeekSide Peek,
    PetRect Rect,
    PetRect Card,
    double Scale = 1.0);

public static class PetLayoutEngine
{
    public const double PetSize = 104;
    public const double CenterRatio = 0.50;
    public const double PeekRatio = 0.40;

    public static PetPeekSide SideForCard(int columnIndex, int columnCount, bool isPetCard)
    {
        if (isPetCard && columnIndex == columnCount / 2) return PetPeekSide.Inside;
        // Peek at the outer edge of the highlighted card: C1's pet enters
        // from the right edge, while C3's enters from the left edge.
        if (columnIndex == 0 && columnCount > 1) return PetPeekSide.Right;
        if (columnIndex == columnCount - 1 && columnCount > 1) return PetPeekSide.Left;
        return PetPeekSide.Top;
    }

    public static PetPlacement Compute(IReadOnlyList<PetRect> columns, int visibleHighlightColumn, bool petCardSelected, bool animatingOut = false)
    {
        if (columns.Count == 0) return default;
        var column = Math.Clamp(visibleHighlightColumn, 0, columns.Count - 1);
        var card = columns[column];
        var side = SideForCard(column, columns.Count, petCardSelected);
        if (petCardSelected && side == PetPeekSide.Inside)
        {
            var size = Math.Min(PetSize, Math.Min(card.Width * 0.34, card.Height * 0.40));
            var centerRect = new PetRect(card.Left + (card.Width - size) / 2.0, card.Top + (card.Height - size) / 2.0 + 8, size, size);
            return new PetPlacement(true, false, -1, column, PetPeekSide.Inside, centerRect, card, 1.0);
        }
        var peekSize = Math.Clamp(Math.Min(card.Width, card.Height) * 0.24, 64, 88);
        var gap = 6.0;
        var hidden = animatingOut ? peekSize * 0.78 : 0;
        PetRect rect;
        switch (side)
        {
            case PetPeekSide.Left:
                rect = new PetRect(card.Left - gap - peekSize + (animatingOut ? -hidden : 0), card.Top + card.Height - peekSize - 28, peekSize, peekSize);
                break;
            case PetPeekSide.Right:
                rect = new PetRect(card.Right + gap + (animatingOut ? hidden : 0), card.Top + 30, peekSize, peekSize);
                break;
            case PetPeekSide.Top:
                rect = new PetRect(card.Left + (card.Width - peekSize) / 2.0, card.Top - gap - peekSize + (animatingOut ? -hidden : 0), peekSize, peekSize);
                break;
            default:
                rect = new PetRect(card.Left + 3, card.Bottom + gap + (animatingOut ? hidden : 0), peekSize, peekSize);
                break;
        }
        // Keep the peek's anchor inside the target card's rounded boundary;
        // only the animated start/leave phase offsets the rect outside it.
        return new PetPlacement(true, animatingOut, -1, column, side, rect, card, peekSize / PetSize);
    }

    public static PetPlacement Leaving(IReadOnlyList<PetRect> columns, int previousColumn, bool petCardWasSelected)
    {
        if (columns.Count == 0) return default;
        var column = Math.Clamp(previousColumn, 0, columns.Count - 1);
        var placement = Compute(columns, column, petCardWasSelected, animatingOut: true);
        if (petCardWasSelected && placement.Peek == PetPeekSide.Inside)
        {
            var card = placement.Card;
            var size = 76.0;
            var rect = new PetRect(card.Left + card.Width * 0.24, card.Top + card.Height * 0.73, size, size);
            return placement with { Rect = rect, Animating = true, Scale = size / PetSize };
        }
        return placement;
    }
}

internal static class DesktopPetIconCache
{
    private static ImageSource? _icon;
    private static bool _loaded;
    public static ImageSource? Icon
    {
        get
        {
            if (_loaded) return _icon;
            _loaded = true;
            try
            {
                var dshHome = Environment.GetEnvironmentVariable("DSH_HOME");
                if (string.IsNullOrWhiteSpace(dshHome))
                    dshHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
                var path = Path.Combine(dshHome, "profiles", "desktop", "node_modules", "whale-girl", "icon.png");
                if (!File.Exists(path)) return _icon;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                _icon = bitmap;
            }
            catch { _icon = null; }
            return _icon;
        }
    }
}

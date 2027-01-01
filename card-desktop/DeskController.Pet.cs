using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace CardDesk;
public sealed partial class DeskController
{
    private void InitializeDesktopPet()
    {
        _desktopPet.Reload(_settings.PetAssetDirectory, _settings.PetPeekDirectory);
        EnsureDesktopPetBinding(persist: false);
        _state.PetEnabled = true;
        _state.PetSourceLabel = _desktopPet.SourceLabel;
        _state.PetState = _desktopPet.ActiveState;
        _state.PetStatusText = _desktopPet.IsSpeaking ? Loc.T("本地陪伴中") : Loc.T("本机状态 · 0 token");
        AppLog.Write("DesktopPet: initialized source=" + _desktopPet.SourceLabel + " available=" + _desktopPet.IsAvailable
            + " assets=" + (string.IsNullOrWhiteSpace(_settings.PetAssetDirectory) ? "(auto)" : _settings.PetAssetDirectory)
            + " peeks=" + (string.IsNullOrWhiteSpace(_settings.PetPeekDirectory) ? "(auto)" : _settings.PetPeekDirectory));
    }

    /// <summary>Reloads pet sprites and peek art after the provider directories change.</summary>
    private void ApplyPetProviderSettings()
    {
        try
        {
            _desktopPet.Reload(_settings.PetAssetDirectory, _settings.PetPeekDirectory);
            RefreshPetVisual(force: true);
            _view.RefreshShell();
            AppLog.Write("PetProvider: assets=" + (string.IsNullOrWhiteSpace(_settings.PetAssetDirectory) ? "(auto)" : _settings.PetAssetDirectory)
                + " peeks=" + (string.IsNullOrWhiteSpace(_settings.PetPeekDirectory) ? "(auto)" : _settings.PetPeekDirectory)
                + " source=" + _desktopPet.SourceLabel + " available=" + _desktopPet.IsAvailable);
        }
        catch (Exception error)
        {
            AppLog.Warn("PetProvider: reload failed " + error.Message);
        }
    }

    /// <summary>Publishes the custom presets in settings to the shared mode rail.</summary>
    private void SyncScenarioModes()
    {
        ScenarioModes.SetCustomModes(CustomScenarioModes.Resolve(_settings.CustomModes));
        if (_settings.CustomModes.Count > 0)
        {
            AppLog.Write("ScenarioModes: custom=" + string.Join(",", _settings.CustomModes.Select(mode => mode.Id + "=" + mode.Label)));
        }
    }

    /// <summary>Saves the first three cards' active apps as a named custom preset.</summary>
    private void AddCustomScenarioModeFromCurrent(string label)
    {
        label = (label ?? "").Trim();
        if (label.Length == 0)
        {
            SetBottomStatus("请提供情景名称");
            return;
        }
        if (label.Length > CustomScenarioModes.MaxLabelLength) label = label[..CustomScenarioModes.MaxLabelLength];
        if (_settings.CustomModes.Count >= CustomScenarioModes.MaxCount)
        {
            SetBottomStatus(Loc.F("最多保存 {0} 个自定义情景", CustomScenarioModes.MaxCount));
            return;
        }
        if (_settings.CustomModes.Any(mode => string.Equals(mode.Label, label, StringComparison.OrdinalIgnoreCase)))
        {
            SetBottomStatus(Loc.T("已有同名情景：") + label);
            return;
        }
        var keys = _settings.Cards.Take(3)
            .Select(card => (card.AppKey ?? "").Trim().ToLowerInvariant())
            .ToList();
        if (keys.Count < 3 || keys.Any(key => key.Length == 0)
            || keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
        {
            SetBottomStatus("需要三张已绑定不同应用的卡片才能保存情景");
            return;
        }
        var mode = new CustomScenarioMode
        {
            Id = "custom-" + Guid.NewGuid().ToString("N")[..8],
            Label = label,
            AppKeys = keys,
        };
        _settings.CustomModes.Add(mode);
        _settings.Normalize();
        SyncScenarioModes();
        SettingsStore.Save(_settings);
        AppLog.Write("ScenarioModes: added id=" + mode.Id + " label=" + mode.Label + " apps=" + string.Join(",", mode.AppKeys));
        SetBottomStatus(Loc.F("已添加情景「{0}」", label), 5000);
        _view.RefreshShell();
    }

    /// <summary>Removes a custom preset by id or label and re-validates the active mode.</summary>
    private void RemoveCustomScenarioMode(string keyOrLabel)
    {
        var target = (keyOrLabel ?? "").Trim();
        if (target.Length == 0) return;
        var removed = _settings.CustomModes.RemoveAll(mode =>
            string.Equals(mode.Id, target, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode.Label, target, StringComparison.OrdinalIgnoreCase));
        if (removed == 0)
        {
            SetBottomStatus(Loc.F("未找到自定义情景：{0}", target));
            return;
        }
        _settings.Normalize();
        SyncScenarioModes();
        SettingsStore.Save(_settings);
        _state.CurrentMode = _settings.CurrentMode;
        _state.ModeLabel = GetModeLabel(_settings.CurrentMode);
        AppLog.Write("ScenarioModes: removed " + target + " active=" + _settings.CurrentMode);
        SetBottomStatus(Loc.F("已移除情景「{0}」", target), 5000);
        _view.RefreshShell();
    }

    private PetPeekSide SideForCardLayout(int columnIndex, int columnCount, bool isPetCardSelected)
    {
        return PetLayoutEngine.SideForCard(columnIndex, columnCount, isPetCardSelected);
    }

    /// <summary>
    /// Keep the local pet as a non-hosted central card. Existing user cards
    /// are retained (one central multi-app binding is mutated only if needed);
    /// no external process or model call is launched.
    /// </summary>
    private void EnsureDesktopPetBinding(bool persist)
    {
        _settings.Normalize();
        // If the pet already lives on the first page, use it as the central card.
        var firstPage = Math.Min(3, _settings.Cards.Count);
        for (var i = 0; i < firstPage; i++)
        {
            var card = _settings.Cards[i];
            if (!(card is not null && string.Equals(card.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase)))
                continue;
            var target = i == 1 ? i : 1;
            if (target >= _settings.Cards.Count) target = _settings.Cards.Count - 1;
            if (target != i)
            {
                (_settings.Cards[i], _settings.Cards[target]) = (_settings.Cards[target], _settings.Cards[i]);
            }
            _petIndexCache = target;
            if (persist) SettingsStore.Save(_settings);
            return;
        }

        if (_settings.Cards.Count < 3)
        {
            while (_settings.Cards.Count < 3) _settings.Cards.Add(new CardConfig { Id = Guid.NewGuid().ToString("N"), AppKey = "", Span = 0, BoundApps = new List<string>() });
        }
        var central = _settings.Cards[1];
        // If the user's existing center card is free, bind the pet directly.
        // Otherwise keep the existing app and use the center card's single
        // fixed binding slot as the common central pet presentation.
        if (PetCardMigrationPolicy.ShouldPreserveUserTop(central))
        {
            // The centre card already carries the pet AND the user picked
            // another bound app as its active top. Startup must not steal that
            // saved selection back to the pet; the pet remains available from
            // the same card's app list and keeps its edge-peek presentation.
            _petIndexCache = -1;
        }
        else if (string.IsNullOrWhiteSpace(central.AppKey))
        {
            central.SetSingleApp(DesktopPetService.AppKey);
            _petIndexCache = 1;
        }
        else
        {
            var bindings = new List<string>();
            if (!string.IsNullOrWhiteSpace(central.AppKey)) bindings.Add(central.AppKey.ToLowerInvariant());
            foreach (var bound in central.BoundApps ?? new List<string>())
            {
                var value = (bound ?? "").Trim().ToLowerInvariant();
                if (value.Length > 0 && !bindings.Contains(value, StringComparer.OrdinalIgnoreCase)) bindings.Add(value);
            }
            // The center card holds the resident pet as a virtual local slot.
            // Do not discard unrelated bound apps; retain up to three entries.
            if (!bindings.Contains(DesktopPetService.AppKey, StringComparer.OrdinalIgnoreCase))
            {
                if (bindings.Count >= 3) bindings.RemoveAt(bindings.Count - 1);
                bindings.Add(DesktopPetService.AppKey);
            }
            central.BoundApps = bindings;
            central.AppKey = DesktopPetService.AppKey;
            _petIndexCache = 1;
        }
        central.Span = 4;
        if (persist) SettingsStore.Save(_settings);
    }

    /// <summary>
    /// A user can select another app stored on the center card. After that
    /// interaction the pet is the top peek only until the user selects the
    /// pet entry again. The migration above must not immediately steal that
    /// active top back when all three bindings have already been saved.
    /// </summary>
    private void NormalizePetCardAfterUserSwitch(int slot)
    {
        if (slot < 0 || slot >= _settings.Cards.Count) return;
        var card = _settings.Cards[slot];
        if (!card.BoundApps!.Contains(DesktopPetService.AppKey, StringComparer.OrdinalIgnoreCase)) return;
        if (string.Equals(card.AppKey, DesktopPetService.AppKey, StringComparison.OrdinalIgnoreCase)) return;
        _petIndexCache = -1;
    }

    private void TriggerPetWalkIfChanged()
    {
        var now = DateTime.UtcNow;
        if (!_petWalkInProgress && _petPreviousColumn >= 0 && _petPreviousColumn == _lastPetSelectedIndex % 3)
        {
            _petPreviousColumn = Array.FindIndex(_state.VisibleCardIndices ?? Array.Empty<int>(), index => index == _petPreviousColumn);
        }
        if (_petPreviousColumn < 0)
        {
            _petPreviousColumn = FindPetCardIndex() == _selectedCardIndex ? 1 : Math.Clamp(_selectedCardIndex % 3, 0, 2);
            _petPreviousWasSelected = FindPetCardIndex() == _selectedCardIndex;
        }
        _petWalkInProgress = true;
        _petWalkStartedUtc = now;
        _petWalkEndUtc = now.AddMilliseconds(520);
        RefreshPetVisual(force: true);
    }

    private void OnPetPokeRequested()
    {
        var next = _desktopPet.IsSpeaking ? " playful" : " welcome";
        SetBottomStatus(Loc.T("鲸鱼娘在等你切换卡片") + next, 1800);
        TriggerPetWalkIfChanged();
    }

    private bool _walkInProgressForLog() => _petWalkInProgress;

    private void DrawDesktopPet(DrawingContext dc)
    {
        if (!_state.PetEnabled || _state.PetPlacement is null || !_state.PetPlacement.Visible) return;
        if (_state.PetPlacement.Side != PetPeekSide.Inside) return;
        var placement = _state.PetPlacement;
        var target = placement.Rect;
        var center = new Point(target.Left + target.Width / 2, target.Top + target.Height / 2 - 6);
        var glow = Math.Max(28, target.Width * 0.47);
        var glowBrush = new RadialGradientBrush(Color.FromArgb(56, 255, 157, 89), Color.FromArgb(0, 255, 157, 89));
        dc.DrawEllipse(glowBrush, null, new Point(target.Left + target.Width * 0.5, target.Top + target.Height * 0.57), glow, glow * 0.85);
        var drawn = _desktopPet.DrawSprite(dc, new Rect(target.Left, target.Top, target.Width, target.Height),
            placement.IsWalking || _petWalkInProgress);
        if (!drawn)
        {
            // Always render a crisp fallback silhouette if the optional
            // whale-girl asset directory is unavailable.
            dc.DrawEllipse(PetFallbackBrush, null, new Point(target.Left + target.Width * 0.5, target.Top + target.Height * 0.53),
                target.Width * 0.23, target.Height * 0.26);
            dc.DrawEllipse(PetTextBrush, null, new Point(target.Left + target.Width * 0.43, target.Top + target.Height * 0.48), 2.4, 2.4);
            dc.DrawEllipse(PetTextBrush, null, new Point(target.Left + target.Width * 0.57, target.Top + target.Height * 0.48), 2.4, 2.4);
        }
    }

    private void RefreshPetVisual(bool force = false)
    {
        RenderStats.PetRefreshCount++;
        var petStart = Stopwatch.GetTimestamp();
        try
        {
            RefreshPetVisualCore(force);
        }
        finally
        {
            RenderStats.PetTicks += Stopwatch.GetTimestamp() - petStart;
        }
    }

    private void RefreshPetVisualCore(bool force = false)
    {
        if (_disposed || _exiting) return;
        if (_viewMode == "detail")
        {
            var wasVisible = _state.PetPlacement?.Visible == true;
            _state.PetPlacement = new PetPlacementInfo { Visible = false };
            try { _petPeekWindow?.HidePeek(); } catch { }
            if (force || wasVisible) _view.InvalidatePet();
            return;
        }
        var now = DateTime.UtcNow;
        // Focus/expanded view has one full-width card. The pet should peek
        // from the top centre of that card (the same top peek image used when
        // C2 is highlighted in the three-card view), not keep the old side
        // placement from the previous desktop layout.
        if (_viewMode == "focus")
        {
            _petWalkInProgress = false;
        }
        var visible = _state.VisibleCardIndices ?? Array.Empty<int>();
        var columns = DeskGeometry.ColumnRects(_view.ActualWidth, _view.ActualHeight, _state.ColumnSpans);
        var rects = columns.Take(Math.Min(columns.Length, visible.Length)).Select(PetRect.FromRect).ToArray();
        var highlightedColumn = Array.IndexOf(visible, _selectedCardIndex);
        if (highlightedColumn < 0) highlightedColumn = Math.Clamp(_selectedCardIndex % 3, 0, Math.Max(0, visible.Length - 1));
        var petCardIndex = FindPetCardIndex();
        var petCardSelected = petCardIndex >= 0 && _selectedCardIndex == petCardIndex;
        if (_petWalkInProgress)
        {
            if (now >= _petWalkEndUtc)
            {
                _petWalkInProgress = false;
            }
        }
        else if (!petCardSelected)
        {
            _petWalkInProgress = false;
        }
        _desktopPet.Update(now, _dshSnapshot.AgentStatus, petCardSelected, _petIndexCache >= 0 && petCardSelected, highlightedColumn);
        var placement = _petWalkInProgress
            ? PetLayoutEngine.Compute(rects, Math.Max(0, _petPreviousColumn), _petPreviousWasSelected, animatingOut: true)
            : PetLayoutEngine.Compute(rects, highlightedColumn, petCardSelected);
        _state.PetPeekLabel = placement.Peek.ToString();
        _state.PetState = _desktopPet.ActiveState;
        _state.PetStatusText = _desktopPet.SourceLabel + (petCardSelected ? Loc.T(" · 正常陪伴") : Loc.T(" · 边缘偷看"));
        _state.PetSourceLabel = _desktopPet.SourceLabel;
        _state.PetCardIndex = petCardIndex;
        _state.PetDebugSummary = $"card={petCardIndex} col={highlightedColumn} side={placement.Peek} anim={_petWalkInProgress} state={_desktopPet.ActiveState} frame={_desktopPet.FrameIndex} source={_desktopPet.SourceLabel}";
        var signature = HashCode.Combine(placement.Visible, placement.Peek, placement.Rect.Left, placement.Rect.Top, placement.Rect.Width, placement.CardIndex, _petWalkInProgress, placement.Animating);
        var wasInside = _state.PetPlacement?.Side == PetPeekSide.Inside;
        var placementInfo = _state.PetPlacement ?? new PetPlacementInfo();
        placementInfo.Visible = placement.Visible;
        placementInfo.Animating = placement.Animating;
        placementInfo.Column = placement.CardColumn;
        placementInfo.CardIndex = _petWalkInProgress ? -1 : highlightedColumn;
        placementInfo.Side = placement.Peek;
        placementInfo.Rect = new Rect(placement.Rect.Left, placement.Rect.Top, placement.Rect.Width, placement.Rect.Height);
        placementInfo.Card = new Rect(placement.Card.Left, placement.Card.Top, placement.Card.Width, placement.Card.Height);
        placementInfo.State = _desktopPet.ActiveState;
        placementInfo.Frame = _desktopPet.FrameIndex;
        placementInfo.IsWalking = _petWalkInProgress;
        _state.PetPlacement = placementInfo;
        if (placement.Peek != PetPeekSide.Inside)
        {
            try
            {
                _petPeekWindow ??= new DesktopPetPeekWindow(_desktopPet);
                _petPeekWindow.ShowPeek(_state.PetPlacement, _desktopPet.ActiveState, _petWalkInProgress);
            }
            catch (Exception error)
            {
                AppLog.Write("DesktopPet: peek overlay failed " + error.Message);
            }
        }
        else
        {
            try { _petPeekWindow?.HidePeek(); } catch { }
        }
        var needsInvalidate = force || signature != _petLastPlacementSignature || _state.PetState != _petLastStatus;
        _petLastPlacementSignature = signature;
        _petLastStatus = _state.PetState;
        if (needsInvalidate && ((placement.Visible && placement.Peek == PetPeekSide.Inside) || wasInside))
        {
            _view.InvalidatePet();
        }
        if (_viewMode == "desktop" && _selectedCardIndex != _lastPetSelectedIndex)
        {
            _lastPetSelectedIndex = _selectedCardIndex;
            if (!_petWalkInProgress)
            {
                _petPreviousColumn = highlightedColumn;
                _petPreviousWasSelected = petCardSelected;
            }
        }
    }

    private int _lastPetSelectedIndex = -1;

    private int FindPetCardIndex()
    {
        if (_petIndexCache >= 0 && _petIndexCache < _settings.Cards.Count && IsPetCardCard(_settings.Cards[_petIndexCache])) return _petIndexCache;
        _petIndexCache = -1;
        for (var i = 0; i < _settings.Cards.Count; i++)
        {
            if (IsPetCardCard(_settings.Cards[i])) { _petIndexCache = i; break; }
        }
        return _petIndexCache;
    }

    private static readonly SolidColorBrush CardPetBadgeBrush = UiTheme.Brush(15, 25, 35, 178);
    private static readonly SolidColorBrush CardPetLabelBrush = UiTheme.Brush(15, 25, 35, 210);
    private static readonly SolidColorBrush PetFallbackBrush = UiTheme.Brush(99, 166, 222);
    private static readonly SolidColorBrush PetTextBrush = UiTheme.Brush(242, 246, 250);
    private static readonly Typeface PetTypeface = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Pen PetBadgePen = new(UiTheme.Brush(255, 138, 61, 210), 1);

    private static SolidColorBrush FreezeBrush(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Pen FreezePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

}

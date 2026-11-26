using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NvidiaControlPanelDotNET.Services;

namespace NvidiaControlPanelDotNET.ViewModels;

public sealed record ProfileItem(nint Handle, string Name, bool IsBase, bool IsPredefined)
{
    public string Display => IsBase ? "★ Global settings (Base Profile)" : IsPredefined ? Name : $"{Name}  (user)";
}

public sealed partial class Manage3DViewModel : ViewModelBase, IDisposable
{
    private DrsSession? _session;
    private IReadOnlyList<SettingDefinition> _catalog = [];
    private List<ProfileItem> _allProfiles = [];
    private List<SettingItemViewModel> _items = [];

    public ObservableCollection<ProfileItem> Profiles { get; } = [];
    public ObservableCollection<object> Rows { get; } = [];
    public ObservableCollection<string> Applications { get; } = [];

    [ObservableProperty]
    public partial string ProfileFilter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ProfileItem? SelectedProfile { get; set; }

    [ObservableProperty]
    public partial string SettingFilter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowUndocumented { get; set; }

    [ObservableProperty]
    public partial bool ShowOnlyModified { get; set; }

    [ObservableProperty]
    public partial string? SelectedApplication { get; set; }

    [ObservableProperty]
    public partial string NewProfileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewApplicationName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int PendingChanges { get; private set; }

    public bool IsProgramProfile => SelectedProfile is { IsBase: false };

    public void Initialize()
    {
        Run(() =>
        {
            _catalog = SettingCatalog.Load();
            ReloadSession(null);
        }, "Load driver profiles");
    }

    private void ReloadSession(string? selectName)
    {
        _session?.Dispose();
        _session = new DrsSession();

        var baseHandle = _session.GetBaseProfile();
        var baseInfo = _session.GetProfileInfo(baseHandle);
        _allProfiles = _session.EnumProfiles()
            .Where(p => p.Name != baseInfo.Name)
            .Select(p => new ProfileItem(p.Handle, p.Name, false, p.IsPredefined))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Prepend(new ProfileItem(baseHandle, baseInfo.Name, true, baseInfo.IsPredefined))
            .ToList();

        ApplyProfileFilter();
        SelectedProfile = _allProfiles.FirstOrDefault(p => p.Name == selectName) ?? _allProfiles[0];
        Status = $"{_allProfiles.Count} profiles, {_catalog.Count} known settings.";
    }

    partial void OnProfileFilterChanged(string value) => ApplyProfileFilter();

    private void ApplyProfileFilter()
    {
        var selected = SelectedProfile;
        Profiles.Clear();
        foreach (var p in _allProfiles)
            if (p.IsBase || p.Name.Contains(ProfileFilter, StringComparison.OrdinalIgnoreCase))
                Profiles.Add(p);
        if (selected is not null && Profiles.Contains(selected)) SelectedProfile = selected;
    }

    partial void OnSelectedProfileChanged(ProfileItem? value)
    {
        OnPropertyChanged(nameof(IsProgramProfile));
        if (value is null || _session is null) return;
        Run(() => LoadProfile(value), "Load profile");
    }

    partial void OnSettingFilterChanged(string value) => RebuildRows();
    partial void OnShowUndocumentedChanged(bool value) => RebuildRows();
    partial void OnShowOnlyModifiedChanged(bool value) => RebuildRows();

    private void LoadProfile(ProfileItem profile)
    {
        foreach (var item in _items) item.PropertyChanged -= OnItemChanged;

        _items = new List<SettingItemViewModel>(_catalog.Count);
        foreach (var def in _catalog)
        {
            // The driver merges global values into program profiles (Location = Global).
            var state = _session!.GetSetting(profile.Handle, def.Id);
            if (state is null && !def.IsDocumented) continue;
            var item = new SettingItemViewModel(def, state, profile.IsBase);
            item.PropertyChanged += OnItemChanged;
            _items.Add(item);
        }

        Applications.Clear();
        if (!profile.IsBase)
            foreach (var app in _session!.GetApplications(profile.Handle))
                Applications.Add(app);

        PendingChanges = 0;
        RebuildRows();
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingItemViewModel.IsDirty))
            PendingChanges = _items.Count(i => i.IsDirty);
    }

    private void RebuildRows()
    {
        Rows.Clear();
        string? group = null;
        foreach (var item in _items)
        {
            var def = item.Definition;
            if (def.IsHidden && !ShowUndocumented) continue;
            if (!def.IsDocumented && !ShowUndocumented) continue;
            if (ShowOnlyModified && !item.IsUserDefined && !item.IsDirty) continue;
            if (SettingFilter.Length > 0
                && !def.Name.Contains(SettingFilter, StringComparison.OrdinalIgnoreCase)
                && !def.DriverName.Contains(SettingFilter, StringComparison.OrdinalIgnoreCase)
                && !$"{def.Id:X8}".Contains(SettingFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            if (def.Group != group)
            {
                group = def.Group;
                Rows.Add(new SettingGroupHeader(group.Length > 5 && char.IsDigit(group[0]) ? group[5..] : group));
            }

            Rows.Add(item);
        }
    }

    [RelayCommand]
    private void Apply()
    {
        if (_session is null || SelectedProfile is not { } profile) return;
        Run(() =>
        {
            var changed = 0;
            foreach (var item in _items.Where(i => i.IsDirty))
            {
                if (item.PendingRestore) _session.RestoreSetting(profile.Handle, item.Definition.Id);
                else if (item.IsString) _session.SetString(profile.Handle, item.Definition.Id, item.TextValue);
                else _session.SetDword(profile.Handle, item.Definition.Id, item.DwordValue);
                changed++;
            }

            _session.Save();
            LoadProfile(profile);
            Status = $"Applied {changed} change(s) to \"{profile.Name}\".";
        }, "Apply");
    }

    [RelayCommand]
    private void Revert()
    {
        if (SelectedProfile is { } profile) Run(() => LoadProfile(profile), "Revert");
    }

    [RelayCommand]
    private void RestoreProfileDefaults()
    {
        if (_session is null || SelectedProfile is not { } profile) return;
        Run(() =>
        {
            _session.RestoreProfile(profile.Handle);
            _session.Save();
            LoadProfile(profile);
            Status = $"Restored \"{profile.Name}\" to driver defaults.";
        }, "Restore defaults");
    }

    [RelayCommand]
    private void ReloadAll() => Run(() => ReloadSession(SelectedProfile?.Name), "Reload");

    [RelayCommand]
    private void CreateProfile()
    {
        var name = NewProfileName.Trim();
        if (_session is null || name.Length == 0) return;
        Run(() =>
        {
            _session.CreateProfile(name);
            _session.Save();
            NewProfileName = string.Empty;
            ProfileFilter = string.Empty;
            ReloadSession(name);
            Status = $"Created profile \"{name}\".";
        }, "Create profile");
    }

    [RelayCommand]
    private void DeleteProfile()
    {
        if (_session is null || SelectedProfile is not { IsBase: false } profile) return;
        Run(() =>
        {
            _session.DeleteProfile(profile.Handle);
            _session.Save();
            ReloadSession(null);
            Status = $"Deleted profile \"{profile.Name}\".";
        }, "Delete profile");
    }

    [RelayCommand]
    private void AddApplication()
    {
        var exe = NewApplicationName.Trim();
        if (_session is null || SelectedProfile is not { IsBase: false } profile || exe.Length == 0) return;
        Run(() =>
        {
            _session.AddApplication(profile.Handle, exe);
            _session.Save();
            NewApplicationName = string.Empty;
            LoadProfile(profile);
            Status = $"Added {exe} to \"{profile.Name}\".";
        }, "Add program");
    }

    [RelayCommand]
    private void RemoveApplication()
    {
        if (_session is null || SelectedProfile is not { IsBase: false } profile || SelectedApplication is not { } exe) return;
        Run(() =>
        {
            _session.RemoveApplication(profile.Handle, exe);
            _session.Save();
            LoadProfile(profile);
            Status = $"Removed {exe} from \"{profile.Name}\".";
        }, "Remove program");
    }

    /// <summary>
    /// "Add program" flow from NVIDIA Control Panel: select the profile that already claims the
    /// executable, otherwise create a profile named after it and attach the executable.
    /// </summary>
    public void SelectOrCreateProfileForExecutable(string path)
    {
        if (_session is null) return;
        Run(() =>
        {
            var existing = _session.FindProfileForApplication(path);
            if (existing != 0)
            {
                var name = _session.GetProfileInfo(existing).Name;
                ProfileFilter = string.Empty;
                SelectedProfile = _allProfiles.First(p => p.Name == name);
                Status = $"{Path.GetFileName(path)} already belongs to \"{name}\".";
                return;
            }

            var exe = Path.GetFileName(path);
            var profileName = Path.GetFileNameWithoutExtension(path);
            var handle = _session.CreateProfile(profileName);
            _session.AddApplication(handle, exe);
            _session.Save();
            ProfileFilter = string.Empty;
            ReloadSession(profileName);
            Status = $"Created profile \"{profileName}\" for {exe}.";
        }, "Add program");
    }

    public void Dispose() => _session?.Dispose();
}

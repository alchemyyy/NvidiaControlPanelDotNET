using System.Runtime.InteropServices;
using NvidiaControlPanelDotNET.Native;

namespace NvidiaControlPanelDotNET.Services;

public sealed record DrsProfileInfo(nint Handle, string Name, bool IsPredefined, uint NumApps, uint NumSettings);

public sealed record DrsSettingState(
    uint Id,
    NvdrsSettingType Type,
    NvdrsSettingLocation Location,
    bool IsCurrentPredefined,
    bool IsPredefinedValid,
    uint Dword,
    string Text,
    uint PredefinedDword);

/// <summary>
/// Driver Settings (DRS) session: the database behind "Manage 3D settings".
/// Profile handles are only valid for the lifetime of the session that produced them.
/// </summary>
public sealed unsafe class DrsSession : IDisposable
{
    private nint _session;

    public DrsSession()
    {
        NvApi.Require(NvApi.DrsCreateSession, "NvAPI_DRS_CreateSession");
        nint h;
        NvApi.Check(NvApi.DrsCreateSession(&h), "NvAPI_DRS_CreateSession");
        _session = h;
        try
        {
            NvApi.Check(NvApi.DrsLoadSettings(_session), "NvAPI_DRS_LoadSettings");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_session != 0)
        {
            NvApi.DrsDestroySession(_session);
            _session = 0;
        }
    }

    public void Save() => NvApi.Check(NvApi.DrsSaveSettings(_session), "NvAPI_DRS_SaveSettings");

    public nint GetBaseProfile()
    {
        nint p;
        NvApi.Check(NvApi.DrsGetBaseProfile(_session, &p), "NvAPI_DRS_GetBaseProfile");
        return p;
    }

    public DrsProfileInfo GetProfileInfo(nint profile)
    {
        var info = new NvdrsProfile { Version = NvdrsProfile.Ver };
        NvApi.Check(NvApi.DrsGetProfileInfo(_session, profile, &info), "NvAPI_DRS_GetProfileInfo");
        return new DrsProfileInfo(
            profile,
            new string(info.ProfileName, 0, NvApi.StringLength(info.ProfileName, 2048)),
            info.IsPredefined != 0,
            info.NumOfApps,
            info.NumOfSettings);
    }

    public List<DrsProfileInfo> EnumProfiles()
    {
        uint count;
        NvApi.Check(NvApi.DrsGetNumProfiles(_session, &count), "NvAPI_DRS_GetNumProfiles");
        var list = new List<DrsProfileInfo>((int)count);
        for (uint i = 0; ; i++)
        {
            nint p;
            var status = NvApi.DrsEnumProfiles(_session, i, &p);
            if (status == NvStatus.EndEnumeration) break;
            NvApi.Check(status, "NvAPI_DRS_EnumProfiles");
            list.Add(GetProfileInfo(p));
        }

        return list;
    }

    public List<string> GetApplications(nint profile)
    {
        var info = GetProfileInfo(profile);
        var result = new List<string>((int)info.NumApps);
        if (info.NumApps == 0) return result;

        var count = info.NumApps;
        var apps = (NvdrsApplicationV4*)NativeMemory.AllocZeroed(count, (nuint)sizeof(NvdrsApplicationV4));
        try
        {
            for (var i = 0; i < count; i++) apps[i].Version = NvdrsApplicationV4.Ver;
            NvApi.Check(NvApi.DrsEnumApplications(_session, profile, 0, &count, apps), "NvAPI_DRS_EnumApplications");
            for (var i = 0; i < count; i++)
                result.Add(new string(apps[i].AppName, 0, NvApi.StringLength(apps[i].AppName, 2048)));
        }
        finally
        {
            NativeMemory.Free(apps);
        }

        return result;
    }

    /// <summary>Effective value of a setting for a profile, or null when neither the profile nor the driver defines it.</summary>
    public DrsSettingState? GetSetting(nint profile, uint settingId)
    {
        var s = (NvdrsSetting*)NativeMemory.AllocZeroed((nuint)sizeof(NvdrsSetting));
        try
        {
            s->Version = NvdrsSetting.Ver;
            NvStatus status;
            if (NvApi.DrsGetSettingInternal != null)
            {
                uint x = 0;
                status = NvApi.DrsGetSettingInternal(_session, profile, settingId, s, &x);
            }
            else
            {
                NvApi.Require(NvApi.DrsGetSetting, "NvAPI_DRS_GetSetting");
                status = NvApi.DrsGetSetting(_session, profile, settingId, s);
            }

            if (status == NvStatus.SettingNotFound) return null;
            NvApi.Check(status, "NvAPI_DRS_GetSetting");

            var text = s->SettingType == NvdrsSettingType.WString ? s->CurrentValue.WString
                : s->SettingType == NvdrsSettingType.Binary ? Convert.ToHexString(s->CurrentValue.Binary)
                : string.Empty;
            return new DrsSettingState(
                settingId,
                s->SettingType,
                s->SettingLocation,
                s->IsCurrentPredefined != 0,
                s->IsPredefinedValid != 0,
                s->CurrentValue.Dword,
                text,
                s->PredefinedValue.Dword);
        }
        finally
        {
            NativeMemory.Free(s);
        }
    }

    public void SetDword(nint profile, uint settingId, uint value) =>
        Set(profile, settingId, NvdrsSettingType.Dword, (ref NvdrsSettingUnion u) => u.Dword = value);

    public void SetString(nint profile, uint settingId, string value) =>
        Set(profile, settingId, NvdrsSettingType.WString, (ref NvdrsSettingUnion u) => u.WString = value);

    private delegate void UnionWriter(ref NvdrsSettingUnion value);

    private void Set(nint profile, uint settingId, NvdrsSettingType type, UnionWriter write)
    {
        var s = (NvdrsSetting*)NativeMemory.AllocZeroed((nuint)sizeof(NvdrsSetting));
        try
        {
            s->Version = NvdrsSetting.Ver;
            s->SettingId = settingId;
            s->SettingType = type;
            write(ref s->CurrentValue);
            var status = NvApi.DrsSetSettingInternal != null
                ? NvApi.DrsSetSettingInternal(_session, profile, s, 0, 0)
                : NvApi.DrsSetSetting(_session, profile, s);
            NvApi.Check(status, "NvAPI_DRS_SetSetting");
        }
        finally
        {
            NativeMemory.Free(s);
        }
    }

    /// <summary>Returns a setting to the driver's predefined value, or removes a user-only override.</summary>
    public void RestoreSetting(nint profile, uint settingId)
    {
        var current = GetSetting(profile, settingId);
        if (current is null || current.Location != NvdrsSettingLocation.Current) return;
        var status = current.IsPredefinedValid
            ? NvApi.DrsRestoreProfileDefaultSetting(_session, profile, settingId)
            : NvApi.DrsDeleteProfileSetting(_session, profile, settingId);
        if (status is NvStatus.Ok or NvStatus.SettingNotFound) return;
        NvApi.Check(status, "NvAPI_DRS_RestoreSetting");
    }

    public void RestoreProfile(nint profile) =>
        NvApi.Check(NvApi.DrsRestoreProfileDefault(_session, profile), "NvAPI_DRS_RestoreProfileDefault");

    public nint CreateProfile(string name)
    {
        var info = new NvdrsProfile { Version = NvdrsProfile.Ver };
        CopyString(name, info.ProfileName);
        nint p;
        NvApi.Check(NvApi.DrsCreateProfile(_session, &info, &p), "NvAPI_DRS_CreateProfile");
        return p;
    }

    public void DeleteProfile(nint profile) =>
        NvApi.Check(NvApi.DrsDeleteProfile(_session, profile), "NvAPI_DRS_DeleteProfile");

    public void AddApplication(nint profile, string exeName)
    {
        var app = (NvdrsApplicationV4*)NativeMemory.AllocZeroed((nuint)sizeof(NvdrsApplicationV4));
        try
        {
            app->Version = NvdrsApplicationV4.Ver;
            CopyString(exeName, app->AppName);
            CopyString(exeName, app->UserFriendlyName);
            NvApi.Check(NvApi.DrsCreateApplication(_session, profile, app), "NvAPI_DRS_CreateApplication");
        }
        finally
        {
            NativeMemory.Free(app);
        }
    }

    public void RemoveApplication(nint profile, string exeName)
    {
        var app = (NvdrsApplicationV4*)NativeMemory.AllocZeroed((nuint)sizeof(NvdrsApplicationV4));
        try
        {
            app->Version = NvdrsApplicationV4.Ver;
            CopyString(exeName, app->AppName);
            NvApi.Check(NvApi.DrsDeleteApplicationEx(_session, profile, app), "NvAPI_DRS_DeleteApplicationEx");
        }
        finally
        {
            NativeMemory.Free(app);
        }
    }

    /// <summary>Profile the driver would apply to <paramref name="exePath"/>, or 0 when none matches.</summary>
    public nint FindProfileForApplication(string exePath)
    {
        var app = (NvdrsApplicationV4*)NativeMemory.AllocZeroed((nuint)sizeof(NvdrsApplicationV4));
        try
        {
            app->Version = NvdrsApplicationV4.Ver;
            nint p;
            fixed (char* name = exePath)
            {
                var status = NvApi.DrsFindApplicationByName(_session, name, &p, app);
                if (status == NvStatus.ExecutableNotFound) return 0;
                NvApi.Check(status, "NvAPI_DRS_FindApplicationByName");
            }

            return p;
        }
        finally
        {
            NativeMemory.Free(app);
        }
    }

    private static void CopyString(string value, char* dest)
    {
        var span = new Span<char>(dest, 2048);
        span.Clear();
        value.AsSpan(0, Math.Min(value.Length, 2047)).CopyTo(span);
    }
}

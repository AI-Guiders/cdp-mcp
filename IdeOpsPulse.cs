#nullable enable
using System.Diagnostics;
using System.Text.Json;
using TerminalMcp.Core;

namespace CdpMcp;

/// <summary>
/// One-liner ops comfort: seat · self/sib version · lag · staged · continuity.
/// Cheap — no CDT; safe on every desk/health pulse (ADX: no shell archaeology).
/// Lag compares build identity (+commit when present) or short ProductVersion within the same exe family
/// (service: CdpMcp/CdpService; bridge: CdpMcpBridge) — not across incompatible version schemes.
/// </summary>
internal static class IdeOpsPulse
{
    public static string Line()
    {
        var card = SeatsCard();
        var liveUtc = TryLiveUtc();
        var pending = ReadPending(card.SelfRoot) is not null;
        var los = DeployLosLine(card);
        var cont = StripContPrefix(IdeIgniteArmHost.ContinuityPulseLine());
        var live = liveUtc is { } u ? u.ToString("HH:mm:ss") + "Z" : "?";
        var staged = pending ? "staged" : "clear";
        var selfV = card.SelfVersion ?? "?";
        var sibV = card.SiblingVersion ?? "?";
        var lag = card.Lag ? " · lag" : "";
        return $"ops · seat={card.Seat} · self={selfV} · sib={sibV}{lag} · live={live} · {staged} · {los} · {cont}";
    }

    public static object Snap()
    {
        var card = SeatsCard();
        var liveUtc = TryLiveUtc();
        var pending = ReadPending(card.SelfRoot);
        var deployLos = DeployLosCard(card);
        var contPulse = IdeIgniteArmHost.ContinuityPulseLine();
        return new
        {
            seat = card.Seat,
            self_root = card.SelfRoot,
            sibling_root = card.SiblingRoot,
            self_version = card.SelfVersion,
            sibling_version = card.SiblingVersion,
            lag = card.Lag,
            store = IdeIgniteArmHost.StorePath,
            live_utc = liveUtc?.ToString("o"),
            live_short = liveUtc is { } u ? u.ToString("HH:mm:ss") + "Z" : "?",
            pending,
            deploy_los = deployLos,
            continuity = IdeIgniteArmHost.ContinuitySlice(),
            continuity_pulse = contPulse,
            pulse = Line(),
            next = card.Lag
                ? new
                {
                    remount = "sibling ahead — go=deploy soft self / Reload MCP seat, or work on cdp-debug",
                    health = "cdp_health ops.self_version vs sibling_version"
                }
                : (object?)null
        };
    }

    /// <summary>Mirror ops pulse to flat CIDE chrome latch (not EICAS).</summary>
    public static void PublishGlass()
    {
        var card = SeatsCard();
        var pending = ReadPending(card.SelfRoot) is not null;
        var cont = StripContPrefix(IdeIgniteArmHost.ContinuityPulseLine());
        // Dark Cockpit: silent when clear + continuity idle (armed=0 only) + no lag.
        var continuityIdle = string.Equals(cont, "armed=0", StringComparison.Ordinal);
        var active = pending || !continuityIdle || card.Lag;
        CideSysLatch.Publish(active, Line(), card.Seat, pending);
    }

    public static SeatsSnap SeatsCard()
    {
        var selfRoot = IdeDeploy.ResolveSelfInstallRoot();
        var seat = IdeDeploy.ClassifySeat(selfRoot);
        var siblingRoot = SiblingRootForInstall(seat, selfRoot);
        var selfProbe = TryInstallProbe(selfRoot);
        var sibProbe = TryInstallProbe(siblingRoot);
        var lag = SeatVersionsLag(selfProbe, sibProbe);
        return new SeatsSnap(seat, selfRoot, siblingRoot, selfProbe.ShortVersion, sibProbe.ShortVersion, lag);
    }

    public static object SeatsWire()
    {
        var c = SeatsCard();
        return new
        {
            seat = c.Seat,
            self_root = c.SelfRoot,
            sibling_root = c.SiblingRoot,
            self_version = c.SelfVersion,
            sibling_version = c.SiblingVersion,
            lag = c.Lag
        };
    }

    internal static string SiblingRootForInstall(string seat, string? selfRoot)
    {
        if (IsServiceInstallRoot(selfRoot))
            return IdeDeploy.ServiceTarget;
        return SiblingRootForSeat(seat);
    }

    internal static bool IsServiceInstallRoot(string? installRoot)
    {
        if (string.IsNullOrWhiteSpace(installRoot))
            return false;
        var full = Path.GetFullPath(installRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var service = Path.GetFullPath(IdeDeploy.ServiceTarget).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var staging = service + ".staging";
        return string.Equals(full, service, StringComparison.OrdinalIgnoreCase)
               || full.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
               || string.Equals(full, staging, StringComparison.OrdinalIgnoreCase);
    }

    internal static string SiblingRootForSeat(string seat) => seat switch
    {
        "cdp" => IdeDeploy.DebugTarget,
        "cdp-debug" => IdeDeploy.ReleaseTarget,
        _ => IdeDeploy.ReleaseTarget
    };

    /// <summary>ProductVersion without +commit / metadata suffix.</summary>
    internal static string? ShortVersion(string? productOrFileVersion)
    {
        if (string.IsNullOrWhiteSpace(productOrFileVersion))
            return null;
        var v = productOrFileVersion.Trim();
        var plus = v.IndexOf('+');
        if (plus > 0)
            v = v[..plus];
        var space = v.IndexOf(' ');
        if (space > 0)
            v = v[..space];
        return v.Length == 0 ? null : v;
    }

    internal static string? TryInstallProductVersion(string? installRoot)
        => TryInstallProbe(installRoot).ShortVersion;

    internal static InstallProbe TryInstallProbe(string? installRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(installRoot))
                return default;

            foreach (var name in new[] { "CdpMcp.exe", "CdpMcpBridge.exe", "CdpService.exe" })
            {
                var exe = Path.Combine(installRoot, name);
                if (!File.Exists(exe))
                    continue;

                var info = FileVersionInfo.GetVersionInfo(exe);
                var raw = info.ProductVersion ?? info.FileVersion;
                return new InstallProbe(name, ShortVersion(raw), CommitSuffix(raw));
            }

            return default;
        }
        catch
        {
            return default;
        }
    }

    /// <summary>Build stamp after + in ProductVersion (git SourceRevisionId when stamped).</summary>
    internal static string? CommitSuffix(string? productOrFileVersion)
    {
        if (string.IsNullOrWhiteSpace(productOrFileVersion))
            return null;
        var v = productOrFileVersion.Trim();
        var plus = v.IndexOf('+');
        if (plus < 0 || plus >= v.Length - 1)
            return null;
        var suffix = v[(plus + 1)..];
        var space = suffix.IndexOf(' ');
        if (space > 0)
            suffix = suffix[..space];
        return suffix.Length == 0 ? null : suffix;
    }

    internal static string VersionFamily(string? exeName) => exeName switch
    {
        "CdpMcp.exe" or "CdpService.exe" => "service",
        "CdpMcpBridge.exe" => "bridge",
        _ => "unknown"
    };

    internal static bool SeatVersionsLag(InstallProbe self, InstallProbe sibling)
    {
        if (self.ShortVersion is not { Length: > 0 } || sibling.ShortVersion is not { Length: > 0 })
            return false;

        if (self.CommitSuffix is { Length: > 0 } && sibling.CommitSuffix is { Length: > 0 })
            return !string.Equals(self.CommitSuffix, sibling.CommitSuffix, StringComparison.OrdinalIgnoreCase);

        var selfFamily = VersionFamily(self.ExeName);
        if (selfFamily == "unknown" || !string.Equals(selfFamily, VersionFamily(sibling.ExeName), StringComparison.Ordinal))
            return false;

        return !string.Equals(self.ShortVersion, sibling.ShortVersion, StringComparison.OrdinalIgnoreCase);
    }

    static DateTimeOffset? TryLiveUtc()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                return File.GetLastWriteTimeUtc(exe);
        }
        catch { /* ignore */ }

        return null;
    }

    static string StripContPrefix(string contPulse)
    {
        const string prefix = "ignite · continuity · ";
        return contPulse.StartsWith(prefix, StringComparison.Ordinal)
            ? contPulse[prefix.Length..]
            : contPulse;
    }

    static object? ReadPending(string? installRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(installRoot)) return null;
            var path = Path.Combine(installRoot, "cdp-pending-update.json");
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path));
        }
        catch
        {
            return new { ok = false, error = "pending_unreadable" };
        }
    }

    /// <summary>LOSA-style deploy observability (aviation transfer): in-flight job, pending, live slots.</summary>
    public static object DeployLosCard(SeatsSnap? card = null)
    {
        card ??= SeatsCard();
        var inFlight = TryDeployInFlightKind();
        var pending = ReadPending(card.Value.SelfRoot) is not null;
        var slots = CdpSlotRegistry.Fresh(CdpProfile.StateRoot).Count;
        return new
        {
            deploy_in_flight = inFlight,
            pending_staged = pending,
            slot_count = slots,
            pulse = DeployLosLine(card.Value),
            hint = inFlight is not null
                ? "Deploy job running — bridge_wait holds CallTool; poll cdp_lifecycle_last kind=deploy."
                : pending
                    ? "Staged .next pending — mode=apply or mode=rollout step apply_staged."
                    : "Routine ship: cdp_deploy (default mode=ship)."
        };
    }

    static string DeployLosLine(SeatsSnap card)
    {
        var inFlight = TryDeployInFlightKind();
        if (inFlight is not null)
            return $"deploy={inFlight}";
        if (ReadPending(card.SelfRoot) is not null)
            return "deploy=pending";
        var slots = CdpSlotRegistry.Fresh(CdpProfile.StateRoot).Count;
        return slots > 0 ? $"slots={slots}" : "deploy=idle";
    }

    static string? TryDeployInFlightKind()
    {
        try
        {
            return DurableJobStore.TryGetInFlightKind("deploy");
        }
        catch
        {
            return null;
        }
    }

    public readonly record struct SeatsSnap(
        string Seat,
        string? SelfRoot,
        string SiblingRoot,
        string? SelfVersion,
        string? SiblingVersion,
        bool Lag);

    internal readonly record struct InstallProbe(
        string? ExeName,
        string? ShortVersion,
        string? CommitSuffix);
}

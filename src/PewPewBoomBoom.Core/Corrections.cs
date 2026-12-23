namespace PewPewBoomBoom.Core;

/// <summary>One thing to change in Windows.</summary>
/// <param name="Key">The same for repeated corrections of the same thing.</param>
public abstract record Correction(string Key);

public sealed record SetSessionLevel(string SessionId, Level Level) : Correction($"session {SessionId}");

public sealed record SetDeviceLevel(string DeviceId, Level Level) : Correction($"level {DeviceId}");

public sealed record SetDefaultDevice(DeviceFlow Flow, string DeviceId) : Correction($"default {Flow}");

public sealed record SetProcessDevice(int ProcessId, string? DeviceId) : Correction($"route {ProcessId}");

namespace FuXi.Api.Database.Entities;

/// <summary>The default settings every new User starts with.</summary>
public static class ConfigDefaults
{
    private const string ROTATION_COUNT_NAME = "Rotation Count";
    private const string ROTATION_PERIOD_NAME = "Rotation period";
    private const string REINFORCEMENT_PERIOD_NAME = "Reinforcement period";
    private const string NOTIFICATION_PERIOD_NAME = "Notification period";
    private const string NOTIFICATION_START_TIME_NAME = "Default notification start time";
    private const string NOTIFICATION_END_TIME_NAME = "Default notification end time";

    /// <summary>The 6 default rows, without a UserId and without an Id.</summary>
    public static Config[] Create() =>
    [
        Number(ROTATION_COUNT_NAME, ConfigCodes.ROTATION_COUNT, "20"),
        Number(ROTATION_PERIOD_NAME, ConfigCodes.ROTATION_PERIOD, "15"),
        Number(REINFORCEMENT_PERIOD_NAME, ConfigCodes.REINFORCEMENT_PERIOD, "10800"),
        Number(NOTIFICATION_PERIOD_NAME, ConfigCodes.NOTIFICATION_PERIOD, "15"),
        Time(NOTIFICATION_START_TIME_NAME, ConfigCodes.NOTIFICATION_START_TIME, "09:00"),
        Time(NOTIFICATION_END_TIME_NAME, ConfigCodes.NOTIFICATION_END_TIME, "22:00"),
    ];

    private static Config Number(string name, string code, string value) =>
        new() { Name = name, Code = code, Value = value, InputType = InputType.Number };

    private static Config Time(string name, string code, string value) =>
        new() { Name = name, Code = code, Value = value, InputType = InputType.Time };
}

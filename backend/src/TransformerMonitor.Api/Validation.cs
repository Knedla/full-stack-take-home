namespace TransformerMonitor.Api;

// Messages of the validation problems the endpoints return.
public static class Validation
{
    // Query binding takes a number for an enum too, e.g. sort=7, so the endpoints check that the value
    // is one of the names.
    public static string OneOf<TEnum>() where TEnum : struct, Enum =>
        $"Must be one of: {string.Join(", ", Enum.GetNames<TEnum>())}.";
}

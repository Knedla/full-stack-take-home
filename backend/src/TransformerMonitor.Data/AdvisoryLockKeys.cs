namespace TransformerMonitor.Data;

// Keys of the PostgreSQL advisory locks the apps take, in one place so that they never collide.
// Constants, not configuration: processes with different keys would no longer keep each other out.
public static class AdvisoryLockKeys
{
    public const long CreatePartitions = 7001;
    public const long ClosePartitions = 7002;
    public const long Import = 7003;
}

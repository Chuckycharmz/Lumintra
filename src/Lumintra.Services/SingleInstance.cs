using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using Lumintra.Core;

namespace Lumintra.Services;

public sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private int? ownerThreadId;
    private bool disposed;

    public SingleInstance() : this(DefaultName()) { }

    internal SingleInstance(string name) => mutex = new Mutex(initiallyOwned: false, name);

    public bool TryAcquire()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (ownerThreadId.HasValue)
        {
            EnsureOwnerThread();
            return true;
        }
        try
        {
            if (!mutex.WaitOne(0))
                return false;
        }
        catch (AbandonedMutexException) { }
        ownerThreadId = Environment.CurrentManagedThreadId;
        return true;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        if (ownerThreadId.HasValue)
        {
            EnsureOwnerThread();
            mutex.ReleaseMutex();
            ownerThreadId = null;
        }
        mutex.Dispose();
        disposed = true;
    }

    private void EnsureOwnerThread()
    {
        if (ownerThreadId != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException(LocalizedText.Choose(
                "The mutex must be used and released on the UI thread that acquired it.",
                "Le mutex doit etre utilise et libere sur le thread UI qui l'a acquis."));
    }

    internal static string DefaultName()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (identity.User is { } sid)
                return $@"Local\{AppIdentity.StableId}.{sid.Value}";
        }
        catch (Exception exception) when (exception is SecurityException or UnauthorizedAccessException) { }
        using var process = Process.GetCurrentProcess();
        return $@"Local\{AppIdentity.StableId}.Session{process.SessionId}";
    }
}
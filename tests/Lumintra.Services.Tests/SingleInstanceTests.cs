using Xunit;

namespace Lumintra.Services.Tests;

public sealed class SingleInstanceTests
{
    [Fact]
    public void NameIsStableAndLocalToUserOrSession()
    {
        Assert.StartsWith(@"Local\Lumintra.", SingleInstance.DefaultName());
        Assert.Equal(SingleInstance.DefaultName(), SingleInstance.DefaultName());
    }

    [Fact]
    public void AcquisitionIsNonBlockingIdempotentAndReleasedOnDispose()
    {
        var name = $@"Local\Lumintra.Tests.{Guid.NewGuid():N}";
        using (var first = new SingleInstance(name))
        {
            Assert.True(first.TryAcquire());
            Assert.True(first.TryAcquire());
            OnThread(() =>
            {
                using var second = new SingleInstance(name);
                Assert.False(second.TryAcquire());
            });
        }
        OnThread(() =>
        {
            using var next = new SingleInstance(name);
            Assert.True(next.TryAcquire());
        });
    }

    [Theory]
    [InlineData("en", "The mutex must be used and released on the UI thread that acquired it.")]
    [InlineData("fr", "Le mutex doit etre utilise et libere sur le thread UI qui l'a acquis.")]
    public void WrongThreadCannotReleaseOwnershipAndOwnerCanStillDispose(string language, string expected)
    {
        using var instance = new SingleInstance($@"Local\Lumintra.Tests.{Guid.NewGuid():N}");
        Assert.True(instance.TryAcquire());
        OnThread(() =>
        {
            using var culture = new UiCultureScope(language);
            Assert.Equal(expected, Assert.Throws<InvalidOperationException>(instance.Dispose).Message);
        });
        Assert.True(instance.TryAcquire());
        instance.Dispose();
        instance.Dispose();
        Assert.Throws<ObjectDisposedException>(() => instance.TryAcquire());
    }

    [Fact]
    public void AbandonedMutexCanBeAcquired()
    {
        var name = $@"Local\Lumintra.Tests.{Guid.NewGuid():N}";
        using var instance = new SingleInstance(name);
        OnThread(() =>
        {
            using var abandoned = new Mutex(false, name);
            Assert.True(abandoned.WaitOne(0));
        });
        Assert.True(instance.TryAcquire());
    }

    private static void OnThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception exception) { error = exception; }
        }) { IsBackground = true };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "Le mutex ne doit pas bloquer.");
        Assert.Null(error);
    }
}
using System;
using System.Threading;
using NUnit.Framework;

namespace Clerin.UnityRemote.Tests
{
    static class Waiting
    {
        /// <summary>For what other threads do.</summary>
        public static void Eventually(Func<bool> condition, string what, int seconds = 8)
        {
            for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; Thread.Sleep(10))
                if (condition())
                    return;
            Assert.Fail(what);
        }
    }
}

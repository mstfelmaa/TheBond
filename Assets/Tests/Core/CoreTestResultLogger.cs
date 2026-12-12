#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace TheBond.Tests.Core
{
    /// <summary>
    /// Editor-only: logs a one-line summary of every test run (including Play Mode runs, which
    /// reload the domain) so results are visible in the Console and to automation.
    /// </summary>
    [InitializeOnLoad]
    internal static class CoreTestResultLogger
    {
        static CoreTestResultLogger()
        {
            ScriptableObject.CreateInstance<TestRunnerApi>().RegisterCallbacks(new Callbacks());
        }

        private class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.HasChildren) return;
                string where = result.TestStatus == TestStatus.Failed && !string.IsNullOrEmpty(result.StackTrace)
                    ? " @ " + result.StackTrace.Trim().Replace("\n", " | ")
                    : "";
                Debug.Log($"[CoreTests] {result.TestStatus}: {result.FullName} {result.Message}{where}");
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                Debug.Log($"[CoreTests] RUN FINISHED {result.TestStatus} passed={result.PassCount} failed={result.FailCount} skipped={result.SkipCount}");
            }
        }
    }
}
#endif

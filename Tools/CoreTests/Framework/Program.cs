using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace Ship.CoreTests.Framework
{
    /// <summary>
    /// Minimal dependency-free test runner. Discovers every public [Fact] method on every public
    /// type in this assembly, runs each in its own try/catch, prints PASS/FAIL per test plus a
    /// summary, and returns a non-zero process exit code if anything failed - the same contract a
    /// real `dotnet test` run would provide. See Tools/CoreTests/build-and-test.sh for why this
    /// exists instead of xunit.
    /// </summary>
    public static class Program
    {
        public static int Main()
        {
            var assembly = Assembly.GetExecutingAssembly();
            var testMethods = assembly.GetTypes()
                .Where(t => t.IsPublic)
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
                .Where(m => m.GetCustomAttribute<FactAttribute>() != null)
                .OrderBy(m => m.DeclaringType!.FullName, StringComparer.Ordinal)
                .ThenBy(m => m.Name, StringComparer.Ordinal)
                .ToList();

            if (testMethods.Count == 0)
            {
                Console.Error.WriteLine("No [Fact] test methods were discovered. Treating this as a failure.");
                return 1;
            }

            int passed = 0;
            int failed = 0;
            var sw = Stopwatch.StartNew();

            foreach (var method in testMethods)
            {
                string name = $"{method.DeclaringType!.Name}.{method.Name}";
                try
                {
                    object? instance = method.IsStatic ? null : Activator.CreateInstance(method.DeclaringType!);
                    method.Invoke(instance, Array.Empty<object>());
                    Console.WriteLine($"  PASS  {name}");
                    passed++;
                }
                catch (TargetInvocationException tie) when (tie.InnerException != null)
                {
                    Console.WriteLine($"  FAIL  {name}");
                    Console.WriteLine($"        {tie.InnerException.GetType().Name}: {tie.InnerException.Message}");
                    failed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  FAIL  {name}");
                    Console.WriteLine($"        {ex.GetType().Name}: {ex.Message}");
                    failed++;
                }
            }

            sw.Stop();
            Console.WriteLine();
            Console.WriteLine($"{passed + failed} tests, {passed} passed, {failed} failed, {sw.ElapsedMilliseconds} ms");

            return failed == 0 ? 0 : 1;
        }
    }
}

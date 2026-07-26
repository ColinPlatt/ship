using System;
using System.Collections.Generic;
using System.Linq;

namespace Ship.CoreTests.Framework
{
    public sealed class AssertionFailedException : Exception
    {
        public AssertionFailedException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void Equal<T>(T expected, T actual, string? because = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                Fail($"Expected <{Describe(expected)}> but got <{Describe(actual)}>.", because);
            }
        }

        public static void NotEqual<T>(T notExpected, T actual, string? because = null)
        {
            if (EqualityComparer<T>.Default.Equals(notExpected, actual))
            {
                Fail($"Expected value to differ from <{Describe(notExpected)}> but it did not.", because);
            }
        }

        public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string? because = null)
        {
            var e = expected.ToList();
            var a = actual.ToList();
            if (!e.SequenceEqual(a))
            {
                Fail($"Expected sequence [{string.Join(",", e)}] but got [{string.Join(",", a)}].", because);
            }
        }

        public static void True(bool condition, string? because = null)
        {
            if (!condition)
            {
                Fail("Expected condition to be true.", because);
            }
        }

        public static void False(bool condition, string? because = null)
        {
            if (condition)
            {
                Fail("Expected condition to be false.", because);
            }
        }

        public static TException Throws<TException>(Action action, string? because = null) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException ex)
            {
                return ex;
            }
            catch (Exception ex)
            {
                Fail($"Expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}", because);
                throw; // unreachable
            }
            Fail($"Expected {typeof(TException).Name} to be thrown but no exception was thrown.", because);
            throw new InvalidOperationException("unreachable");
        }

        private static void Fail(string message, string? because)
        {
            string suffix = because is null ? "" : $" ({because})";
            throw new AssertionFailedException(message + suffix);
        }

        private static string Describe<T>(T value) => value switch
        {
            null => "null",
            string s => s,
            _ => value.ToString() ?? value.GetType().Name,
        };
    }
}

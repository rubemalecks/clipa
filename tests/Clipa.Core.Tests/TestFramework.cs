using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Clipa.Core.Tests
{
    /// <summary>
    /// Mini framework de testes (sem NuGet: o build usa apenas o compilador do .NET Framework).
    /// Métodos marcados com [Test] em qualquer classe deste assembly são executados.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute
    {
    }

    public sealed class AssertionException : Exception
    {
        public AssertionException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void Equal<T>(T expected, T actual, string message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new AssertionException(string.Format("Esperado <{0}>, obtido <{1}>. {2}", expected, actual, message));
        }

        public static void True(bool condition, string message = null)
        {
            if (!condition) throw new AssertionException("Esperado verdadeiro. " + message);
        }

        public static void False(bool condition, string message = null)
        {
            if (condition) throw new AssertionException("Esperado falso. " + message);
        }

        public static void Null(object value, string message = null)
        {
            if (value != null) throw new AssertionException("Esperado null, obtido <" + value + ">. " + message);
        }

        public static void NotNull(object value, string message = null)
        {
            if (value == null) throw new AssertionException("Esperado não nulo. " + message);
        }

        public static void Throws<TException>(Action action) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            catch (Exception ex)
            {
                throw new AssertionException(string.Format("Esperado {0}, lançado {1}: {2}", typeof(TException).Name, ex.GetType().Name, ex.Message));
            }
            throw new AssertionException("Esperado " + typeof(TException).Name + ", nada foi lançado.");
        }
    }

    internal static class TestRunner
    {
        private static int Main()
        {
            var tests = Assembly.GetExecutingAssembly().GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.Name)
                .ToList();

            int passed = 0, failed = 0;
            foreach (MethodInfo test in tests)
            {
                string name = test.DeclaringType.Name + "." + test.Name;
                try
                {
                    object instance = test.IsStatic ? null : Activator.CreateInstance(test.DeclaringType);
                    test.Invoke(instance, null);
                    passed++;
                    Console.WriteLine("  PASS  " + name);
                }
                catch (TargetInvocationException ex)
                {
                    failed++;
                    Console.WriteLine("  FAIL  " + name + " -> " + ex.InnerException.Message);
                }
            }

            Console.WriteLine();
            Console.WriteLine("Total: {0} | Aprovados: {1} | Falhas: {2}", tests.Count, passed, failed);
            return failed == 0 && tests.Count > 0 ? 0 : 1;
        }
    }
}

// A tiny stand-in for xUnit: runs the [Fact]/[Theory] tests of the engine and network test
// projects as a console app, without NuGet packages. For machines where `dotnet test` can't
// restore xunit (an offline sandbox); with internet, `dotnet test` is the normal way.
// Usage: dotnet run --project tools/TestRunner/Engine [-- <part of a test class name>] [--skipped]
using System.Collections;
using System.Reflection;
namespace Xunit
{
    [AttributeUsage(AttributeTargets.Method)] public class FactAttribute : Attribute { public string? Skip { get; set; } }
    [AttributeUsage(AttributeTargets.Method)] public class TheoryAttribute : FactAttribute { }
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)] public class InlineDataAttribute : Attribute { public object?[] Data { get; } public InlineDataAttribute(params object?[] data) { Data = data; } }
    public class AssertException : Exception { public AssertException(string m) : base(m) { } }
    public static class Assert
    {
        static void Fail(string m) => throw new AssertException(m);
        public static void True(bool c, string? m = null) { if (!c) Fail("Expected true. " + m); }
        public static void True(bool? c, string? m = null) { if (c != true) Fail("Expected true. " + m); }
        public static void False(bool c, string? m = null) { if (c) Fail("Expected false. " + m); }
        public static void False(bool? c, string? m = null) { if (c != false) Fail("Expected false. " + m); }
        static bool Eq(object? a, object? b)
        {
            if (a is IEnumerable ea && b is IEnumerable eb && a is not string && b is not string)
                return ea.Cast<object?>().SequenceEqual(eb.Cast<object?>());
            return Equals(a, b);
        }
        static string S(object? o) => o is IEnumerable e && o is not string ? "[" + string.Join(", ", e.Cast<object?>()) + "]" : o?.ToString() ?? "null";
        public static void Equal<T>(T expected, T actual) { if (!Eq(expected, actual)) Fail($"Expected {S(expected)} but got {S(actual)}"); }
        public static void Equal<T>(IEnumerable<T>? expected, IEnumerable<T>? actual) { if (!Eq(expected, actual)) Fail($"Expected {S(expected)} but got {S(actual)}"); }
        public static void NotEqual<T>(T expected, T actual) { if (Eq(expected, actual)) Fail("Expected not equal"); }
        public static void Same(object? e, object? a) { if (!ReferenceEquals(e, a)) Fail($"Not same: {e} vs {a}"); }
        public static void NotSame(object? e, object? a) { if (ReferenceEquals(e, a)) Fail($"Same: {e}"); }
        public static void Null(object? o) { if (o != null) Fail($"Expected null, got {o}"); }
        public static void NotNull(object? o) { if (o == null) Fail("Expected not null"); }
        public static void Empty(IEnumerable e) { if (e.Cast<object>().Any()) Fail("Expected empty: " + S(e)); }
        public static void NotEmpty(IEnumerable e) { if (!e.Cast<object>().Any()) Fail("Expected not empty"); }
        public static T Single<T>(IEnumerable<T> e) { var l = e.ToList(); if (l.Count != 1) Fail($"Expected single, got {l.Count}: {S(l)}"); return l[0]; }
        public static T Single<T>(IEnumerable<T> e, Predicate<T> p) => Single(e.Where(x => p(x)));
        public static void Contains(string sub, string? actual) { if (actual == null || !actual.Contains(sub)) Fail($"'{actual}' does not contain '{sub}'"); }
        public static void DoesNotContain(string sub, string? actual) { if (actual != null && actual.Contains(sub)) Fail($"'{actual}' contains '{sub}'"); }
        public static void Contains<T>(T item, IEnumerable<T> e) { if (!e.Contains(item)) Fail($"Does not contain {item}: {S(e)}"); }
        public static void Contains<T>(IEnumerable<T> e, Predicate<T> p) { if (!e.Any(x => p(x))) Fail("No matching item: " + S(e)); }
        public static void DoesNotContain<T>(T item, IEnumerable<T> e) { if (e.Contains(item)) Fail($"Should not contain {item}"); }
        public static void DoesNotContain<T>(IEnumerable<T> e, Predicate<T> p) { if (e.Any(x => p(x))) Fail("Has matching item"); }
        public static T IsType<T>(object? o) { if (o is null || o.GetType() != typeof(T)) Fail($"Expected {typeof(T)} got {o?.GetType()}"); return (T)o!; }
        public static void IsNotType<T>(object? o) { if (o is not null && o.GetType() == typeof(T)) Fail($"Did not expect {typeof(T)}"); }
        public static T IsAssignableFrom<T>(object? o) { if (o is not T t) { Fail($"Expected {typeof(T)} got {o?.GetType()}"); return default!; } return t; }
        public static void InRange<T>(T v, T lo, T hi) where T : IComparable<T> { if (v.CompareTo(lo) < 0 || v.CompareTo(hi) > 0) Fail($"{v} not in [{lo},{hi}]"); }
        public static void All<T>(IEnumerable<T> e, Action<T> a) { foreach (var x in e) a(x); }
        public static T Throws<T>(Action a) where T : Exception
        {
            try { a(); } catch (T ex) when (ex.GetType() == typeof(T)) { return ex; } catch (Exception ex) { Fail($"Expected {typeof(T).Name}, got {ex.GetType().Name}: {ex.Message}"); }
            Fail($"Expected {typeof(T).Name}, nothing thrown"); return null!;
        }
        public static T Throws<T>(Func<object?> a) where T : Exception => Throws<T>(() => { a(); });
    }
}
public static class Runner
{
    // Tests with [Fact(Skip = "...")] are skipped, like in xUnit. With --skipped they run too
    // (except ones whose reason contains "[crash]": they would take the whole process down), and a
    // failure there is expected: such tests describe Hearthstone rules the engine doesn't follow yet.
    public static int Main(string[] args)
    {
        var runSkipped = args.Contains("--skipped");
        var filter = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        int pass = 0, fail = 0, skipped = 0, expectedFail = 0, unexpectedPass = 0;
        foreach (var t in typeof(Runner).Assembly.GetTypes())
        foreach (var m in t.GetMethods().Where(m => m.GetCustomAttribute<Xunit.FactAttribute>() != null))
        {
            if (filter is not null && !t.Name.Contains(filter)) continue;
            var skip = m.GetCustomAttribute<Xunit.FactAttribute>()!.Skip;
            if (skip is not null && (!runSkipped || skip.Contains("[crash]")))
            {
                skipped++;
                if (runSkipped) Console.WriteLine($"NOT RUN {t.Name}.{m.Name}: {skip}");
                continue;
            }
            var rows = m.GetCustomAttributes<Xunit.InlineDataAttribute>().Select(d => d.Data).ToList();
            if (rows.Count == 0) rows.Add(null!);
            foreach (var row in rows)
            {
                object? inst = null;
                try
                {
                    inst = Activator.CreateInstance(t);
                    m.Invoke(inst, row);
                    if (skip is null) pass++;
                    else { unexpectedPass++; Console.WriteLine($"PASSES NOW {t.Name}.{m.Name}: remove its Skip ({skip})"); }
                }
                catch (TargetInvocationException ex)
                {
                    var message = $"{ex.InnerException?.GetType().Name}: {ex.InnerException?.Message} {ex.InnerException?.InnerException?.Message}";
                    if (skip is null) { fail++; Console.WriteLine($"FAIL {t.Name}.{m.Name}: {message}"); }
                    else { expectedFail++; Console.WriteLine($"EXPECTED FAIL {t.Name}.{m.Name}: {message}"); }
                }
                finally { (inst as IDisposable)?.Dispose(); }
            }
        }
        Console.WriteLine(runSkipped
            ? $"Passed: {pass}, Failed: {fail}, expected failures: {expectedFail}, skipped tests that pass now: {unexpectedPass}, not run: {skipped}"
            : $"Passed: {pass}, Failed: {fail}, Skipped: {skipped}");
        return fail == 0 ? 0 : 1;
    }
}

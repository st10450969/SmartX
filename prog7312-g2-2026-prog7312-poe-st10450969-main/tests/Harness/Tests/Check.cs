public static class Check
{
    public static int Failures;
    public static int Passed;
    public static void That(string name, bool condition, string detail = "")
    {
        if (condition) { Passed++; Console.WriteLine($"PASS  {name} {detail}"); }
        else { Failures++; Console.WriteLine($"FAIL  {name} {detail}"); }
    }
}

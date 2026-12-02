StructureTests.Run();
GraphTests.Run();
Console.WriteLine($"\n{Check.Passed} passed, {Check.Failures} failed");
return Check.Failures == 0 ? 0 : 1;

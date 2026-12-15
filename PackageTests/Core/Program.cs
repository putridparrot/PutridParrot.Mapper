using PackageTests;

Checks.CheckMapperClasses();
Checks.CheckThrowsForCycle("cyclic graph", node => node.ToDto());

return Checks.Finish();

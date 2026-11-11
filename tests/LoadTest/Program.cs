using System.Runtime.Loader;
using DeadworksManaged.Api;

// Usage: LoadTest <ChaosEventsPlugin.dll>
// Deadworks loads plugins from a byte stream (so Assembly.Location is empty) and calls OnLoad.
// Outside the game there is no timer system, so OnLoad is expected to get as far as its first
// Timer call and stop there. Anything thrown before that point fails the test; a native call
// made at load time crashes the process, which fails it too.

var asm = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(File.ReadAllBytes(args[0])));
var type = asm.GetTypes().Single(t => typeof(IDeadworksPlugin).IsAssignableFrom(t) && !t.IsAbstract);
var plugin = (IDeadworksPlugin)Activator.CreateInstance(type)!;

var configProp = type.GetProperty("Config")!;
var config = (IConfig)Activator.CreateInstance(configProp.PropertyType)!;
config.Validate();
configProp.SetValue(plugin, config);

try {
	plugin.OnLoad(false);
	Console.WriteLine("OnLoad completed");
} catch (InvalidOperationException ex) when (ex.Message.Contains("Timer system not initialized")) {
	Console.WriteLine("OnLoad reached the timer setup (needs the game); everything before it ran fine");
} catch (Exception ex) {
	Console.Error.WriteLine($"OnLoad failed: {ex}");
	return 1;
}
return 0;

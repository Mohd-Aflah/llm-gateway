// Runs both measurements and saves them as JSON. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

using System.Runtime.InteropServices;
using System.Text.Json;
using Gateway.Measure;

if (args is not [var output])
{
    Console.Error.WriteLine("Usage: Gateway.Measure OUTPUT.json");
    return 1;
}

Console.WriteLine("Measuring the added time");
var overhead = await Overhead.Measure();
Console.WriteLine("Measuring bursts against a budget");
var burst = await Burst.Measure();
var result = new
{
    when = DateTime.UtcNow.ToString("yyyy-MM-dd"),
    machine = $"{Environment.ProcessorCount} processors, {RuntimeInformation.OSDescription}, "
        + RuntimeInformation.FrameworkDescription,
    overhead,
    burst,
};
var format = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
var json = JsonSerializer.Serialize(result, format);
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
await File.WriteAllTextAsync(output, json + "\n");
Console.WriteLine(json);
return 0;

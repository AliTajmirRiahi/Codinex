using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using Codinex.Core.Models.References;

namespace Codinex.VisualStudio.References;

internal static class WindowsEventLogReferences
{
    private const int MaxEventsPerChannel = 50;
    private const string RecentEventsQuery =
        "*[System[TimeCreated[timediff(@SystemTime) <= 86400000]]]";

    public static IReadOnlyList<ReferenceItem> ReadRecent()
    {
        var items = new List<(DateTime Timestamp, ReferenceItem Reference)>();
        var applicationRead = TryReadChannel("Application", items);
        var systemRead = TryReadChannel("System", items);

        if (!applicationRead && !systemRead)
        {
            throw new InvalidOperationException("Windows Event Viewer could not be read.");
        }

        return items.OrderByDescending(item => item.Timestamp).Select(item => item.Reference).ToList();
    }

    private static bool TryReadChannel(string channel, List<(DateTime, ReferenceItem)> items)
    {
        try
        {
            var query = new EventLogQuery(channel, PathType.LogName, RecentEventsQuery)
            {
                ReverseDirection = true
            };

            using var reader = new EventLogReader(query);
            for (var index = 0; index < MaxEventsPerChannel; index++)
            {
                using var entry = reader.ReadEvent();
                if (entry == null) break;

                var eventTime = entry.TimeCreated;
                var timestamp = eventTime.GetValueOrDefault();
                var provider = entry.ProviderName ?? channel;
                var severity = entry.Level switch
                {
                    1 => "Critical",
                    2 => "Error",
                    3 => "Warning",
                    4 => "Information",
                    5 => "Verbose",
                    _ => "Event"
                };
                var date = eventTime.HasValue ? $"{timestamp:MM-dd HH:mm} " : string.Empty;
                var message = ReadMessage(entry);
                var summary = $"{date}{severity} {channel} #{entry.Id} {provider}";
                var content = string.IsNullOrEmpty(message) ? summary : $"{summary} | {message}";

                items.Add((timestamp, new ReferenceItem
                {
                    Id = $"windows-event:{channel}:{entry.RecordId}:{timestamp.Ticks}:{entry.Id}",
                    Name = $"#{entry.Id} {provider}",
                    Description = string.IsNullOrEmpty(message) ? $"{date}{channel} · {severity}" : $"{date}{channel} · {severity} · {message}",
                    Type = ReferenceKind.Log,
                    Icon = "symbols/symbol-event",
                    Metadata = new ReferenceMetadata { Content = content }
                }));
            }

            return true;
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string ReadMessage(EventRecord entry)
    {
        try
        {
            var message = entry.FormatDescription();
            var firstLine = message?.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            return firstLine?.Length > 160 ? firstLine.Substring(0, 160) : firstLine;
        }
        catch (EventLogException)
        {
            // Publisher message resources are not always installed.
            return null;
        }
    }
}

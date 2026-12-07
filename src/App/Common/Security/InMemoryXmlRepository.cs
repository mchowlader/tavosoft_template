using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace TavoSoft.App.Common.Security;

/// <summary>
/// Thread-safe in-memory DataProtection key repository for automated tests where filesystem XML storage is unavailable.
/// </summary>
public sealed class InMemoryXmlRepository : IXmlRepository
{
    private readonly Lock _gate = new();
    private readonly List<XElement> _elements = [];

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        lock (_gate)
        {
            return _elements.Select(e => new XElement(e)).ToArray();
        }
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        ArgumentNullException.ThrowIfNull(element);

        lock (_gate)
        {
            _elements.Add(new XElement(element));
        }
    }
}

using System.Threading.Tasks;

namespace NRS.Mvvm.Interfaces;

public interface ISendMessage
{
    Task SendMessage(object parent, string message, object? data = null);
}

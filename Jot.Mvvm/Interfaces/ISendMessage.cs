using System.Threading.Tasks;

namespace Jot.Mvvm.Interfaces;

public interface ISendMessage
{
    Task SendMessage(object parent, string message, object? data = null);
}

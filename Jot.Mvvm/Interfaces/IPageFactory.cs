using Avalonia.Controls;
using Jot.Mvvm.Models;
using Jot.Mvvm.ViewModels;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Jot.Mvvm.Interfaces
{
    public interface IPageFactory
    {
        Task<PageFactoryItem> GetPage(ISendMessage mainWindow, string pageName, bool useNew = false);
        List<PageFactoryCatalogItem> GetPageCatalog(ISendMessage mainWindow);
        Task PopulatePageViewModelFactories(ISendMessage mainWindow);
    }
}
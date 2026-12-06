using Avalonia.Controls;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.Models;
using Jot.Mvvm.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Jot.Mvvm.Implementations
{
    public abstract class PageFactory : IPageFactory
    {
        protected readonly List<PageFactoryItemGenerator> _pageViewModelFactories = [];
        private readonly List<PageFactoryItem> _pageViewModelCache = [];

        public abstract Task PopulatePageViewModelFactories(ISendMessage mainWindow);

        public List<PageFactoryCatalogItem> GetPageCatalog(ISendMessage mainWindow)
        {
            string? previousGroup = null;
            var catalog = new List<PageFactoryCatalogItem>();
            foreach (var x in _pageViewModelFactories)
            {
                catalog.Add(new PageFactoryCatalogItem
                {
                    Title = x.Title,
                    ShortTitle = x.ShortTitle,
                    IsNavigable = x.IsNavigable,
                    Name = x.Name,
                    GroupHeader = x.Group is not null && x.Group != previousGroup ? x.Group : null
                });
                previousGroup = x.Group;
            }
            return catalog;
        }
        public async Task<PageFactoryItem> GetPage(ISendMessage mainWindow, string pageName, bool useNew = false)
        {
            if (_pageViewModelFactories.Count == 0)
            {
                await PopulatePageViewModelFactories(mainWindow);
            }

            if (_pageViewModelCache.Any(x => x.Name == pageName) && !useNew)
            {
                return _pageViewModelCache.First(x => x.Name == pageName);
            }

            var pageFactoryItem = _pageViewModelFactories.FirstOrDefault(x => x.Name == pageName) ?? throw new InvalidOperationException($"Page factory item for '{pageName}' not found.");
            var item = pageFactoryItem.FactoryFunction();

            await item.PageViewModel.Initialize();

            var cacheItem = _pageViewModelCache.FirstOrDefault(x => x.Name == pageName);
            if (cacheItem is not null)
            {
                _pageViewModelCache.Remove(cacheItem);
            }

            _pageViewModelCache.Add(item);

            return item;
        }
    }
}

using Avalonia.Controls.Notifications;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NRS.Mvvm.DTO;
using NRS.Mvvm.Support.Constants;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Mvvm.ViewModels
{
    public abstract partial class CatalogPanelViewModelBase<TCatalogDto, TEntity>(PageViewModel _parent, INotificationManager _notificationManager) : PanelViewModel(_parent, _notificationManager)
                                where TCatalogDto : DtoBase<TCatalogDto, TEntity>
    {
        [ObservableProperty]
        private ObservableCollection<TCatalogDto> catalog = [];

        [ObservableProperty]
        private bool showInactive = false;

        [ObservableProperty]
        private bool isSaveEnabled = false;

        protected abstract Task PopulateCatalog();

        public override async Task Initialize()
        {
            await PopulateCatalog();
            CheckSaveEnabled();
        }

        [RelayCommand]
        public async virtual Task RefreshCatalog()
        {
            await PopulateCatalog();
            CheckSaveEnabled();
            await Parent.SendMessage(this, MessageConstants.CATALOG_REFRESHED);
        }

        [RelayCommand]
        public async virtual Task HandleItemClicked(TCatalogDto item)
        {
            await Parent.SendMessage(this, MessageConstants.ITEM_SELECTED, item);
        }

        public override Task SendMessage(object parent, string message, object? data = null)
        {
            if (parent != this)
            {
                switch (message)
                {
                    case MessageConstants.PROPERTY_CHANGED:
                    case MessageConstants.ITEM_DELETED:
                    case MessageConstants.ITEM_UNDELETED:
                        CheckSaveEnabled();
                        break;
                }
            }

            return Task.CompletedTask;
        }

        protected virtual void CheckSaveEnabled()
        {
            IsSaveEnabled = false;
            if (Catalog.Count > 0)
            {
                var countOfDeleted = Catalog.Where(x => x.IsDeleted).Count();
                var changesWithoutErrors = Catalog.Where(x => x.HasChanges && !x.HasErrors).Count();
                var changesWithErrors = Catalog.Where(x => x.HasChanges && x.HasErrors && !x.IsDeleted).Count();

                IsSaveEnabled = (countOfDeleted + changesWithoutErrors) > 0 && changesWithErrors == 0;
            }
        }

        protected void NotifySave(int added, int deleted, int updated, int ignored)
        {
            NotificationManager.Show(
                new Notification(
                "Save Successful",
                $"Save Complete: {added} Added, {updated} Updated, {deleted} Deleted, {ignored} Ignored",
                NotificationType.Success));
        }

        protected (int added, int deleted, int updated, int ignored) GetItemSaveCounts(List<TCatalogDto> items)
        {
            var added = items.Count(x => x.IsNew && !x.IsDeleted);
            var deleted = items.Count(x => x.IsDeleted && !x.IsNew);
            var updated = items.Count(x => x.HasChanges && !x.IsNew && !x.IsDeleted);
            var ignored = items.Count(x => x.IsDeleted && x.IsNew);

            return (added, deleted, updated, ignored);
        }
    }
}

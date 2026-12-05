using Avalonia.Controls.Notifications;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NRS.Mvvm.DTO;
using NRS.Mvvm.Support.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Mvvm.ViewModels
{
    public abstract partial class EditPanelViewModelBase<TDto, TEntity>(PageViewModel _parent, INotificationManager _notificationManager) : PanelViewModel(_parent, _notificationManager)
        where TDto : DtoBase<TDto, TEntity>
    {
        [ObservableProperty]
        private TDto? currentItem = default;

        public override Task SendMessage(object parent, string message, object? data = null)
        {
            if (parent != this)
            {
                switch (message)
                {
                    case MessageConstants.ITEM_SELECTED:
                        if (data is not null && data is TDto item)
                        {
                            CurrentItem = item;
                        }
                        break;
                    case MessageConstants.CATALOG_REFRESHED:
                        CurrentItem = default;
                        break;
                }
            }

            return Task.CompletedTask;
        }

        [RelayCommand]
        public abstract Task SaveItem();

        [RelayCommand]
        public async virtual Task CancelEdit()
        {
            if (CurrentItem is not null)
            {
                await CurrentItem.RollBackChaneges();
            }
        }

        [RelayCommand]
        public async virtual Task DeleteItem()
        {
            if (CurrentItem is not null)
            {
                if (CurrentItem.IsDeleted)
                {
                    await CurrentItem.UndeleteItem();
                }
                else
                {
                    await CurrentItem.DeleteItem();
                    CurrentItem = null;
                }

            }
        }

        protected void NotifySave()
        {
            NotificationManager.Show(
                new Avalonia.Controls.Notifications.Notification(
                    "Save Successful",
                    "The item has been saved successfully.",
                    NotificationType.Success));
        }
    }
}

using Avalonia.Controls.Notifications;
using CommunityToolkit.Mvvm.ComponentModel;
using NRS.Mvvm.DTO;
using NRS.Mvvm.Support.Constants;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Mvvm.ViewModels
{
    public partial class SupplementalPanelViewModelBase<TDto, TEntity>(PageViewModel _parent, INotificationManager _notificationManager) : PanelViewModel(_parent, _notificationManager)
        where TDto : DtoBase<TDto, TEntity>
    {
        [ObservableProperty]
        private TDto? currentItem = default;

        protected virtual Task NotifyItemChanged()
        {
            return Task.CompletedTask;
        }

        public override async Task SendMessage(object parent, string message, object? data = null)
        {
            if (parent != this)
            {
                switch (message)
                {
                    case MessageConstants.ITEM_SELECTED:
                        if (data is not null && data is TDto item)
                        {
                            CurrentItem = item;
                            await NotifyItemChanged();
                        }
                        break;
                    case MessageConstants.CATALOG_REFRESHED:
                        CurrentItem = default;
                        await NotifyItemChanged();
                        break;
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls.Notifications;

namespace NRS.Mvvm.ViewModels
{
    public partial class BlankPanelViewModel(PageViewModel _parent, INotificationManager _notificationManager) : PanelViewModel(_parent, _notificationManager)
    {
    }
}

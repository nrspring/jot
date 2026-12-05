using CommunityToolkit.Mvvm.ComponentModel;
using NRS.Mvvm.Interfaces;
using NRS.Mvvm.Support.Constants;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NRS.Mvvm.ViewModels
{
    public abstract partial class ThreePanelPageViewModel<TLeftPanel, TCenterPanel, TRightPanel> : PageViewModel
        where TLeftPanel : PanelViewModel
        where TCenterPanel : PanelViewModel
        where TRightPanel : PanelViewModel
    {

        [ObservableProperty]
        private TLeftPanel? leftPanel;

        [ObservableProperty]
        private TCenterPanel? centerPanel;

        [ObservableProperty]
        private TRightPanel? rightPanel;

        protected ThreePanelPageViewModel(ISendMessage _mainWindow) : base(_mainWindow)
        {
            CreatePanelViewModels();
        }

        protected abstract void CreatePanelViewModels();


        public override Task Initialize()
        {
            return Task.WhenAll(
                LeftPanel?.Initialize() ?? Task.CompletedTask,
                CenterPanel?.Initialize() ?? Task.CompletedTask,
                RightPanel?.Initialize() ?? Task.CompletedTask
            );
        }

        public override async Task SendMessage(object parent, string message, object? data = null)
        {
            switch (message)
            {
                case MessageConstants.ITEM_SELECTED:
                case MessageConstants.CATALOG_REFRESHED:
                case MessageConstants.PROPERTY_CHANGED:
                case MessageConstants.ITEM_DELETED:
                case MessageConstants.ITEM_UNDELETED:
                    LeftPanel?.SendMessage(parent, message, data);
                    CenterPanel?.SendMessage(parent, message, data);
                    RightPanel?.SendMessage(parent, message, data);
                    break;
                case MessageConstants.NAVIGATE_TO_PAGE:
                    await MainWindow.SendMessage(this, message, data);
                    break;
            }
        }
    }
}

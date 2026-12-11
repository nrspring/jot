using Avalonia.Controls;
using Jot.Mvvm.Implementations;
using Jot.Mvvm.Interfaces;
using Jot.Mvvm.Models;
using Jot.Mvvm.Support.Constants;
using Jot.Mvvm.ViewModels;

namespace Jot.Tests.App;

public class MvvmTests
{
    sealed class Host : ISendMessage
    {
        public List<(object Parent, string Message, object? Data)> Sent { get; } = [];

        public Task SendMessage(object parent, string message, object? data = null)
        {
            Sent.Add((parent, message, data));
            return Task.CompletedTask;
        }
    }

    sealed class Page(ISendMessage host) : PageViewModel(host)
    {
        public int Initialized { get; private set; }

        public ISendMessage Owner => MainWindow;

        public override Task Initialize()
        {
            Initialized++;
            return Task.CompletedTask;
        }
    }

    sealed class Factory(params PageFactoryItemGenerator[] generators) : PageFactory
    {
        public int Populated { get; private set; }

        public override Task PopulatePageViewModelFactories(ISendMessage mainWindow)
        {
            Populated++;
            _pageViewModelFactories.AddRange(generators);
            return Task.CompletedTask;
        }
    }

    static PageFactoryItemGenerator Generator(string name, Func<PageFactoryItem> make, string? group = null, bool navigable = true) =>
        new() { Title = name + " title", ShortTitle = name + " short", Name = name, Group = group, IsNavigable = navigable, FactoryFunction = make };

    static (PageFactoryItemGenerator Generator, List<Page> Made) Tracked(string name, Host host, string? group = null)
    {
        var made = new List<Page>();
        return (Generator(name, () =>
        {
            var page = new Page(host);
            made.Add(page);
            return new PageFactoryItem { Name = name, PageViewModel = page, Control = new Border() };
        }, group), made);
    }

    // ----- Pages -----

    [Fact]
    public async Task A_page_is_made_and_started_the_first_time_it_is_asked_for()
    {
        var host = new Host();
        var (generator, made) = Tracked("home", host);
        var factory = new Factory(generator);

        var item = await factory.GetPage(host, "home");

        Assert.Equal("home", item.Name);
        Assert.Same(made.Single(), item.PageViewModel);
        Assert.Equal(1, made[0].Initialized);
        Assert.Equal(1, factory.Populated);
    }

    [Fact]
    public async Task A_page_asked_for_again_is_the_same_one_and_is_not_started_again()
    {
        var host = new Host();
        var (generator, made) = Tracked("home", host);
        var factory = new Factory(generator);

        var first = await factory.GetPage(host, "home");
        var second = await factory.GetPage(host, "home");

        Assert.Same(first, second);
        Assert.Single(made);
        Assert.Equal(1, made[0].Initialized);
        Assert.Equal(1, factory.Populated);
    }

    [Fact]
    public async Task A_new_page_can_be_asked_for_and_then_replaces_the_old_one()
    {
        var host = new Host();
        var (generator, made) = Tracked("home", host);
        var factory = new Factory(generator);

        var first = await factory.GetPage(host, "home");
        var fresh = await factory.GetPage(host, "home", useNew: true);
        var after = await factory.GetPage(host, "home");

        Assert.NotSame(first, fresh);
        Assert.Same(fresh, after);
        Assert.Equal(2, made.Count);
        Assert.All(made, x => Assert.Equal(1, x.Initialized));
    }

    [Fact]
    public async Task Pages_are_kept_apart_by_name()
    {
        var host = new Host();
        var (home, homePages) = Tracked("home", host);
        var (admin, adminPages) = Tracked("admin", host);
        var factory = new Factory(home, admin);

        var a = await factory.GetPage(host, "home");
        var b = await factory.GetPage(host, "admin");

        Assert.NotSame(a, b);
        Assert.Single(homePages);
        Assert.Single(adminPages);
    }

    [Fact]
    public async Task A_page_that_is_not_there_is_an_error_that_names_it()
    {
        var host = new Host();
        var factory = new Factory(Tracked("home", host).Generator);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => factory.GetPage(host, "missing"));

        Assert.Contains("missing", error.Message);
    }

    [Fact]
    public async Task A_page_that_cannot_be_started_is_not_kept()
    {
        var host = new Host();
        var attempts = 0;
        var factory = new Factory(Generator("flaky", () =>
        {
            attempts++;
            return new PageFactoryItem { Name = "flaky", PageViewModel = new FailingPage(host), Control = new Border() };
        }));

        await Assert.ThrowsAsync<InvalidOperationException>(() => factory.GetPage(host, "flaky"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => factory.GetPage(host, "flaky"));

        Assert.Equal(2, attempts);
    }

    sealed class FailingPage(ISendMessage host) : PageViewModel(host)
    {
        public override Task Initialize() => throw new InvalidOperationException("no");
    }

    // ----- The menu -----

    [Fact]
    public async Task The_catalog_has_each_pages_titles_and_whether_it_can_be_clicked()
    {
        var host = new Host();
        var factory = new Factory(
            Generator("home", () => throw new NotSupportedException()),
            Generator("project", () => throw new NotSupportedException(), navigable: false));
        await factory.PopulatePageViewModelFactories(host);

        var catalog = factory.GetPageCatalog(host);

        Assert.Equal(["home", "project"], catalog.Select(x => x.Name));
        Assert.Equal(["home title", "project title"], catalog.Select(x => x.Title));
        Assert.Equal(["home short", "project short"], catalog.Select(x => x.ShortTitle));
        Assert.Equal([true, false], catalog.Select(x => x.IsNavigable));
    }

    [Fact]
    public async Task A_group_header_is_shown_only_where_the_group_changes()
    {
        var host = new Host();
        var factory = new Factory(
            Generator("top", () => throw new NotSupportedException()),
            Generator("a1", () => throw new NotSupportedException(), group: "Alpha"),
            Generator("a2", () => throw new NotSupportedException(), group: "Alpha"),
            Generator("b1", () => throw new NotSupportedException(), group: "Beta"),
            Generator("a3", () => throw new NotSupportedException(), group: "Alpha"));
        await factory.PopulatePageViewModelFactories(host);

        var headers = factory.GetPageCatalog(host).Select(x => x.GroupHeader).ToList();

        Assert.Equal([null, "Alpha", null, "Beta", "Alpha"], headers);
    }

    // ----- View models -----

    [Fact]
    public async Task A_page_defaults_let_it_start_navigate_away_and_ignore_messages()
    {
        var host = new Host();
        var page = new Page(host);

        var plain = new PageViewModelDefaults(host);

        await plain.Initialize();
        await plain.SendMessage(this, "anything");

        Assert.True(await plain.CanNavigateAwayAsync());
        Assert.Empty(host.Sent);
        Assert.Same(host, page.Owner);
    }

    sealed class PageViewModelDefaults(ISendMessage host) : PageViewModel(host);

    [Fact]
    public void Spinning_raises_a_change_only_when_it_changes()
    {
        var page = new PageViewModelDefaults(new Host());
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        page.IsSpinning = true;
        page.IsSpinning = true;
        page.IsSpinning = false;

        Assert.Equal([nameof(PageViewModel.IsSpinning), nameof(PageViewModel.IsSpinning)], changed);
        Assert.False(page.IsSpinning);
    }

    [Fact]
    public void The_navigate_message_has_the_name_the_pages_listen_for() =>
        Assert.Equal("NavigateToPage", MessageConstants.NAVIGATE_TO_PAGE);
}

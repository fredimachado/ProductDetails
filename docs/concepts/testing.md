# Testing without the outside world

::: tip In short
The tests of this project need no database, no RabbitMQ and no waiting. They replace the outside world with small
stand-ins, including a clock that they can set by hand. This page shows how that works for the rules and for the web
APIs. It also says plainly what these tests cannot tell you, since a stand-in only proves what its author believed.
:::

## A rehearsal with a paper calendar

The music shop wants to be sure that a sale ends when it should. It could start a real sale, wait until Sunday at
midnight and look at the shelf. That takes days, and if something goes wrong, the customers see it.

Or it holds a rehearsal in the back room. The shelf is a table, the notebook is a sheet of paper, and somebody says
"suppose it is Sunday, midnight". The helpers do what they would do. A minute later everybody knows whether the plan
works.

A rehearsal checks the plan. It doesn't check if the glue on the real labels holds. Both kinds of check have their
place, and it is good to know which one you have.

In programming, a **unit test** is such a rehearsal for one small part. The table and the sheet of paper are called
[test doubles](https://martinfowler.com/bliki/TestDouble.html). One that really works, only in a simpler way, is a
**fake**.

## Fakes behind interfaces

The class that decides when a sale begins, `PromotionScheduler`, needs three things: the promotions, the products and a
way to send messages. It asks for them as [interfaces](/concepts/layers), a list of methods without any code. The
running program passes in the classes for MongoDB and RabbitMQ. A test passes in fakes. This one stands in for RabbitMQ:

```csharp
internal sealed class FakeBusPublisher : IBusPublisher
{
    public List<IBusMessage> Published { get; } = [];
    public bool IsDown { get; set; }

    public Task Publish<T>(T message) where T : class, IBusMessage
    {
        if (IsDown)
        {
            throw new InvalidOperationException("The broker is down.");
        }

        Published.Add(message);
        return Task.CompletedTask;
    }
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/tests/ProductDetails.Domain.Tests/Promotions/Fakes.cs)

It "sends" a message by putting it in a list, and the test looks into the list afterwards. It can also play a RabbitMQ
that does not answer. One test sets `IsDown`, runs a pass that fails, switches it off again and checks that the next
pass sends the message. With the real broker you would have to stop a container for that. The fake repositories do the
same job for promotions and products.

No library for test doubles is involved. Hand-written fakes take some lines, and one fake serves many tests. They also
let a test ask about the result, "was a message sent?", rather than about the way there, "was this method called with
these arguments?". A test of the second kind breaks each time somebody tidies up the code, even when it still works.

## A clock you can set

Rules about time are awkward to test, unless the time is an ordinary value. Here a promotion runs from five minutes ago
to five minutes from now:

```csharp
[Fact]
public async Task RunAsync_AppliedPromotion_IsRevertedOnlyWhenItEnds()
{
    // ...
    await _scheduler.RunAsync(Now, CancellationToken.None);
    _publisher.Published.Clear();

    await _scheduler.RunAsync(Now.AddMinutes(4), CancellationToken.None);
    _publisher.Published.Should().BeEmpty();

    await _scheduler.RunAsync(Now.AddMinutes(5), CancellationToken.None);
    _publisher.Published.Should().ContainSingle()
        // ...
    _promotions.IsExpired(promotion.PromotionId!).Should().BeTrue();
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/tests/ProductDetails.Domain.Tests/Promotions/PromotionSchedulerTests.cs)

Five minutes pass in no time. The test also hits the edge exactly. After four minutes nothing happens, and at five the
sale is over. Mistakes in rules about time are nearly always at such edges, so test them on purpose: just before, exactly
at, just after.

Not every class gets the time as a value. The ones that have to look at a clock ask for a
[`TimeProvider`](https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview), and a test passes in one whose
`Now` it can change. The tests for the [admin token](/concepts/authentication) use it to step to one second before and
one second after the hour. Their clock starts in the year 2030, for a clever reason that a comment in the code explains.
If some part read the real clock by mistake, it would be years off, and the test would fail.

One rule escapes. Whether a sale gets the Flash Deal tag depends on `DateTimeOffset.UtcNow`, the real clock, read in the
middle of the handler. No test can set that, and there is none for it. If you want a small first change to this project,
pass a `TimeProvider` in there.

## Testing an API without a network

Some mistakes are not in any one class. Is the endpoint protected at all? Does a wrong password lead to 401? Is the sixth
try refused? For these questions the tests start a real ASP.NET Core application in memory:

```csharp
private static WebApplicationBuilder CreateBuilder(IConfiguration config, TimeProvider clock)
{
    var builder = WebApplication.CreateSlimBuilder();
    builder.WebHost.UseTestServer();

    // Registered before AddAdminAuth, whose TryAdd keeps it.
    builder.Services.AddSingleton(clock);
    builder.Services.AddAdminAuth(config);

    return builder;
}
```

[Source](https://github.com/fredimachado/ProductDetails/blob/main/tests/ProductDetails.Api.Tests/Auth/TestHosts.cs)

`UseTestServer` replaces the web server by one that takes requests directly from the test, without a network port. The
request then goes the usual way, through rate limit, login checks, validation and endpoint. That is a lot of real code
for one test. A tag endpoint that no longer asks for the admin policy, for example, would show up here and in no unit
test.

Note what the tests do not do. They don't start the program itself. They build a small application with only the parts
they need. That keeps MongoDB out, and it has a cost. If somebody removed a line from the real `Program.cs`, or changed
the order of its steps, these tests would still pass.

## What a fake cannot tell you

A fake behaves the way its author thinks the real thing behaves. The query that looks for overlapping promotions is a
good example. The real one is a MongoDB filter. The fake has the same rule once more, written in C#. A test with the
fake could prove that the handler reacts correctly to an overlap, and nobody has written that one yet. If the MongoDB
filter had `<=` where `<` belongs, no test would notice.

::: details The same object, or a copy?
Look closely at two of the fakes. The one for tags hands out a copy of what it stores, as a database would. The one for
products hands out the stored object itself. If a handler changed the product and forgot to save it, the change would be
in the fake all the same, and the test would pass. The first way is better. When you write a fake, hand out copies, or
let the test check that the save method was called. The tag tests do both.
:::

## What the tests cover

There are two test projects, one for the rules in the domain and one for the Product API.

| Covered | Not covered |
|---|---|
| Rules of a product, and of revising it during a sale | The commands that apply and end a sale's price |
| Creating and stopping a promotion | The endpoints of the Promotion API |
| When promotions are announced, also after a failed pass | The worker's loop, and sending over RabbitMQ |
| That a promotion's tags are added only once | The Flash Deal rule, and ending a promotion's tags |
| Login, token, admin policy, rate limit | GraphQL queries and DataLoaders |
| Admin endpoints for products and tags | All MongoDB queries and indexes |
| The text of tags, and the signal to browsers | The web app |

The left column is where most of the decisions are, so it is a good start. The right one has two kinds of gaps. The
commands that apply a sale could be tested tomorrow with the fakes that exist. The MongoDB and RabbitMQ code needs the
real thing.

For that, many projects use [Testcontainers](https://testcontainers.com/). The test starts a real MongoDB in Docker, runs
against it, and throws it away. Such tests take seconds instead of milliseconds. A few of them, for the queries that
matter, catch what no fake can. One step further, [Aspire can start the whole system](https://aspire.dev/testing/overview/)
for a test. One test that creates a promotion and waits for the new price would cover the messages, the queues and both
workers. It would be slow, and it would be the only one that proves the parts fit together.

A common rule of thumb is many small tests, fewer with a real database, and very few that need everything.

## Good habits to copy

- **The name says what should happen.** `RunAsync_PromotionThatEndedBeforeItWasApplied_IsNeverAppliedOrReverted` is long.
  When it fails, you know the problem before you open the file.
- **Tests for what must not happen.** After a refused change, the tests check that nothing was saved and that no signal
  went out.
- **No shared state.** Each test makes its own fakes, so the order of the tests does not matter.

<div class="deeper">

**Go deeper:** [Run the checks](/contributing/checks) has the commands, for the tests and for the web app.
[Domain and infrastructure](/concepts/layers) explains the interfaces that make the fakes possible, and
[Add an endpoint](/contributing/add-an-endpoint) includes writing its test.

</div>

## Learn more

- Martin Fowler, [Mocks aren't stubs](https://martinfowler.com/articles/mocksArentStubs.html)
- Ham Vocke, [The practical test pyramid](https://martinfowler.com/articles/practical-test-pyramid.html)
- Microsoft, [Unit testing best practices](https://learn.microsoft.com/dotnet/core/testing/unit-testing-best-practices)
- Microsoft, [Test ASP.NET Core middleware](https://learn.microsoft.com/aspnet/core/test/middleware), on the test server

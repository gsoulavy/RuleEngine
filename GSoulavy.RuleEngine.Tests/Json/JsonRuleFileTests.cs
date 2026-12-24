using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using GSoulavy.RuleEngine.Json;
using Xunit;

namespace GSoulavy.RuleEngine.Tests.Json
{
   public sealed class JsonRuleFileTests : IDisposable
   {
      private const string Valid = """{"schemaVersion":1,"rules":[{"expression":"f >= @Min","name":"Café"}]}""";
      private readonly IParameterizedRuleEngine _engine = new RuleEngine.Kernel();
      private readonly string _path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");

      [Fact]
      public void ReadErrorsAndInvalidUtf8KeepTheLastSuccessfulSnapshot()
      {
         File.WriteAllText(_path, Valid, Encoding.UTF8);
         var result = _engine.ReloadJsonFile<int>(_path, new {Min = 5});
         Assert.True(result.Succeeded);
         var original = Assert.Single(_engine.GetRules());
         Assert.Equal("Café", original.Name);

         // Invalid bytes in an otherwise valid JSON string must not be silently replaced.
         var bytes = Encoding.UTF8.GetBytes(Valid);
         bytes[Array.IndexOf(bytes, (byte)'C')] = 0xff;
         File.WriteAllBytes(_path, bytes);
         var invalid = _engine.ReloadJsonFile<int>(_path, new {Min = 5});
         Assert.False(invalid.Succeeded);
         Assert.IsType<DecoderFallbackException>(invalid.Error);
         Assert.Null(invalid.Report);
         File.Delete(_path);
         var missing = _engine.ReloadJsonFile<int>(_path);
         Assert.False(missing.Succeeded);
         Assert.IsType<FileNotFoundException>(missing.Error);
         Assert.Null(missing.Report);
         Assert.Equal(original.Id, Assert.Single(_engine.GetRules()).Id);
         Assert.True(_engine.ValidateAll(5, null, new {Min = 5}));
      }

      [Fact]
      public async Task WatcherHandlesAtomicFileReplacementFailuresAndRecoveryWithoutOverlappingReloads()
      {
         using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
         stop.CancelAfter(TimeSpan.FromSeconds(15));
         var notifications = Channel.CreateUnbounded<JsonReloadResult>();
         var active = _engine.RegisterRule(new Rule {Expression = "false"});
         var watch = _engine.WatchJsonFileAsync<int>(_path, TimeSpan.FromMilliseconds(20),
            result => notifications.Writer.TryWrite(result), stop.Token, new {Min = 10});
         try
         {
            var missing = await notifications.Reader.ReadAsync(stop.Token);
            Assert.IsType<FileNotFoundException>(missing.Error);
            Assert.Equal(active, Assert.Single(_engine.GetRules()).Id);

            Publish(Valid);
            Assert.True((await notifications.Reader.ReadAsync(stop.Token)).Succeeded);
            var first = Assert.Single(_engine.GetRules()).Id;
            Assert.NotEqual(active, first);
            Assert.True(_engine.ValidateAll(10, null, new {Min = 10}));

            Publish(Valid);
            await Task.Delay(120, stop.Token);
            Assert.Equal(first, Assert.Single(_engine.GetRules()).Id);
            Assert.False(notifications.Reader.TryRead(out _));

            Publish("{");
            Assert.IsType<JsonException>((await notifications.Reader.ReadAsync(stop.Token)).Error);
            Publish("""{"schemaVersion":1,"rules":[{"expression":"f >"}]}""");
            var invalid = await notifications.Reader.ReadAsync(stop.Token);
            Assert.Equal(ValidationStatus.Error, invalid.Report?.Status);
            Assert.Equal(first, Assert.Single(_engine.GetRules()).Id);

            Publish("""{"schemaVersion":1,"rules":[{"expression":"f < @Min"}]}""");
            Assert.True((await notifications.Reader.ReadAsync(stop.Token)).Succeeded);
            Assert.NotEqual(first, Assert.Single(_engine.GetRules()).Id);
            Assert.False(_engine.ValidateAll(10, null, new {Min = 10}));
         }
         finally
         {
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watch);
         }
      }

      [Fact]
      public async Task WatcherHonorsPreCancellationAndPropagatesCallbackExceptions()
      {
         Publish(Valid);
         using var canceled = new CancellationTokenSource();
         await canceled.CancelAsync();
         var interval = TimeSpan.FromSeconds(1);
         await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _engine.WatchJsonFileAsync<int>(_path, interval, _ => Assert.Fail(), canceled.Token));
         Assert.Empty(_engine.GetRules());

         var token = TestContext.Current.CancellationToken;
         await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _engine.WatchJsonFileAsync<int>(_path, TimeSpan.Zero, _ => Assert.Fail(), token));
         Assert.Empty(_engine.GetRules());
         await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _engine.WatchJsonFileAsync<int>(_path, interval, _ => throw new InvalidOperationException(),
               token, new {Min = 10}));
         Assert.Single(_engine.GetRules());
      }

      private void Publish(string json)
      {
         File.WriteAllText(_path + ".tmp", json);
         File.Move(_path + ".tmp", _path, overwrite: true);
      }

      public void Dispose()
      {
         File.Delete(_path);
         File.Delete(_path + ".tmp");
      }
   }
}

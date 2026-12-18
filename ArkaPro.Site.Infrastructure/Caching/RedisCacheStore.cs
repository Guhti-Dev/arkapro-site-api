using System.Text.Json;
using System.Text.Json.Serialization;
using ArkaPro.Site.Application.Interfaces;
using ArkaPro.Site.Infrastructure.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ArkaPro.Site.Infrastructure.Caching;

/// <summary>
/// Cache em Redis no mesmo padrão do arkapro-api, do manager e da notification, sempre fail-open:
/// erro ou Redis fora → a leitura vai à origem e a operação segue.
/// - Circuit breaker: após falhas seguidas, pula o Redis por 30 s.
/// - Chaves sem TTL (ex.: última cópia boa do conteúdo) ficam fora do epoch: sobrevivem a ele.
/// - Epoch: se uma invalidação se perdeu com o Redis fora, ao voltar todo o cache é descartado.
/// </summary>
public sealed class RedisCacheStore : ICacheStore, ICacheStatus, IDisposable
{
    private const int FailureThreshold = 3;
    private static readonly TimeSpan OpenDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan EpochRefresh = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LogThrottle  = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly RedisSettings _settings;
    private readonly ILogger<RedisCacheStore> _logger;
    private readonly SemaphoreSlim _connectLock = new(1, 1);

    private ConnectionMultiplexer? _mux;
    private int _consecutiveFailures;
    private long _openUntilTicks;
    private int _degraded;
    private long _epoch = -1;
    private long _epochLoadedAtTicks;
    private long _lastLogTicks;
    private long _hits, _misses, _bypassed;

    public RedisCacheStore(IOptions<RedisSettings> settings, ILogger<RedisCacheStore> logger)
    {
        _settings = settings.Value;
        _logger   = logger;
    }

    public bool Enabled => true;
    public bool Available => _mux?.IsConnected == true && !CircuitOpen;
    public object Stats => new { hits = Interlocked.Read(ref _hits), misses = Interlocked.Read(ref _misses), bypassed = Interlocked.Read(ref _bypassed) };

    private bool CircuitOpen => DateTime.UtcNow.Ticks < Interlocked.Read(ref _openUntilTicks);

    public async Task<T> GetOrSetAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan ttl, CancellationToken cancellationToken = default)
    {
        var db = await TryGetDatabaseAsync();
        if (db is null) { Interlocked.Increment(ref _bypassed); return await factory(cancellationToken); }

        string fullKey;
        try
        {
            fullKey = $"{_settings.KeyPrefix}:e{await EpochAsync(db)}:{key}";
            var cached = await db.StringGetAsync(fullKey);
            if (cached.HasValue && TryRead<T>(cached, out var hit)) { Succeeded(); Interlocked.Increment(ref _hits); return hit!; }
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            Failed(ex);
            return await factory(cancellationToken);
        }

        Interlocked.Increment(ref _misses);
        var value = await factory(cancellationToken);
        try
        {
            await db.StringSetAsync(fullKey, JsonSerializer.SerializeToUtf8Bytes(value, Json), ttl);
            Succeeded();
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            Failed(ex);
        }
        return value;
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class
    {
        var db = await TryGetDatabaseAsync();
        if (db is null) return null;
        try
        {
            var cached = await db.StringGetAsync($"{_settings.KeyPrefix}:{key}");
            Succeeded();
            return cached.HasValue && TryRead<T>(cached, out var value) ? value : null;
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            Failed(ex);
            return null;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
    {
        var db = await TryGetDatabaseAsync();
        if (db is null) return;
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json);
            if (ttl is null) await db.StringSetAsync($"{_settings.KeyPrefix}:{key}", bytes);
            else await db.StringSetAsync($"{_settings.KeyPrefix}:{key}", bytes, ttl.Value);
            Succeeded();
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            Failed(ex);
        }
    }

    private async Task<IDatabase?> TryGetDatabaseAsync()
    {
        if (CircuitOpen) return null;
        try
        {
            if (_mux is null)
            {
                await _connectLock.WaitAsync();
                try
                {
                    if (_mux is null)
                    {
                        var options = ConfigurationOptions.Parse(_settings.ConnectionString!);
                        options.AbortOnConnectFail = false;
                        options.ConnectTimeout = 2000;
                        options.SyncTimeout = 300;
                        options.AsyncTimeout = 300;
                        options.ConnectRetry = 2;
                        _mux = await ConnectionMultiplexer.ConnectAsync(options);
                    }
                }
                finally { _connectLock.Release(); }
            }

            if (!_mux.IsConnected) { OpenCircuitIfNeeded(); return null; }

            var db = _mux.GetDatabase();
            if (Interlocked.Exchange(ref _degraded, 0) == 1) await RecoverAsync(db);
            return db;
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            Failed(ex);
            return null;
        }
    }

    private async Task RecoverAsync(IDatabase db)
    {
        try
        {
            var epoch = await db.StringIncrementAsync(EpochKey);
            Interlocked.Exchange(ref _epoch, epoch);
            Interlocked.Exchange(ref _epochLoadedAtTicks, DateTime.UtcNow.Ticks);
            _logger.LogInformation("Redis disponível de novo; cache anterior descartado (epoch {Epoch}).", epoch);
        }
        catch (Exception ex) when (IsCacheFailure(ex))
        {
            MarkDegraded();
            Failed(ex);
        }
    }

    private async Task<long> EpochAsync(IDatabase db)
    {
        var epoch = Interlocked.Read(ref _epoch);
        if (epoch >= 0 && DateTime.UtcNow.Ticks - Interlocked.Read(ref _epochLoadedAtTicks) < EpochRefresh.Ticks) return epoch;

        var v = await db.StringGetAsync(EpochKey);
        epoch = v.HasValue && long.TryParse(v.ToString(), out var n) ? n : 0;
        Interlocked.Exchange(ref _epoch, epoch);
        Interlocked.Exchange(ref _epochLoadedAtTicks, DateTime.UtcNow.Ticks);
        return epoch;
    }

    private string EpochKey => $"{_settings.KeyPrefix}:epoch";

    private static bool TryRead<T>(RedisValue value, out T? result)
    {
        try { result = JsonSerializer.Deserialize<T>((byte[])value!, Json); return true; }
        catch (JsonException) { result = default; return false; }   // formato antigo: vira miss
    }

    private void Succeeded() => Interlocked.Exchange(ref _consecutiveFailures, 0);

    private void Failed(Exception ex)
    {
        OpenCircuitIfNeeded();
        var now = DateTime.UtcNow.Ticks;
        var last = Interlocked.Read(ref _lastLogTicks);
        if (now - last < LogThrottle.Ticks || Interlocked.CompareExchange(ref _lastLogTicks, now, last) != last) return;
        _logger.LogWarning(ex, "Redis indisponível; seguindo sem cache.");
    }

    private void MarkDegraded() => Interlocked.Exchange(ref _degraded, 1);

    private void OpenCircuitIfNeeded()
    {
        if (Interlocked.Increment(ref _consecutiveFailures) < FailureThreshold) return;
        Interlocked.Exchange(ref _openUntilTicks, DateTime.UtcNow.Add(OpenDuration).Ticks);
        Interlocked.Exchange(ref _consecutiveFailures, 0);
    }

    private static bool IsCacheFailure(Exception ex) =>
        ex is RedisException or RedisTimeoutException or RedisConnectionException or TimeoutException or ObjectDisposedException;

    public void Dispose()
    {
        _mux?.Dispose();
        _connectLock.Dispose();
    }
}

/// <summary>Sem Redis: sempre direto à origem.</summary>
public sealed class NoOpCacheStore : ICacheStore, ICacheStatus
{
    public bool Enabled => false;
    public bool Available => false;
    public object Stats => new { };

    public Task<T> GetOrSetAsync<T>(string key, Func<CancellationToken, Task<T>> factory, TimeSpan ttl, CancellationToken cancellationToken = default) =>
        factory(cancellationToken);

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class => Task.FromResult<T?>(null);

    public Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>Estado do cache para o /health/details.</summary>
public interface ICacheStatus
{
    bool Enabled { get; }
    bool Available { get; }
    object Stats { get; }
}

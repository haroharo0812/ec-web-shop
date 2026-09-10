namespace EcShop.Core.Common;

/// <summary>処理の成否と利用者向けメッセージを返す共通の戻り値。</summary>
public class ServiceResult
{
    /// <summary>成功したか。</summary>
    public bool Succeeded { get; init; }

    /// <summary>失敗理由（画面にそのまま出せる日本語）。</summary>
    public string? Error { get; init; }

    /// <summary>成功を表す結果を作る。</summary>
    public static ServiceResult Ok() => new() { Succeeded = true };

    /// <summary>失敗を表す結果を作る。</summary>
    public static ServiceResult Fail(string error) => new() { Succeeded = false, Error = error };
}

/// <summary>値を伴う処理結果。</summary>
/// <typeparam name="T">戻り値の型。</typeparam>
public sealed class ServiceResult<T> : ServiceResult
{
    /// <summary>成功時の値。</summary>
    public T? Value { get; init; }

    /// <summary>成功を表す結果を作る。</summary>
    public static ServiceResult<T> Ok(T value) => new() { Succeeded = true, Value = value };

    /// <summary>失敗を表す結果を作る。</summary>
    public new static ServiceResult<T> Fail(string error) => new() { Succeeded = false, Error = error };
}

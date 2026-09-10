namespace EcShop.Core.Common;

/// <summary>ページングされた一覧。</summary>
/// <typeparam name="T">要素の型。</typeparam>
public sealed class PagedResult<T>
{
    /// <summary>このページの要素。</summary>
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();

    /// <summary>1 始まりのページ番号。</summary>
    public int Page { get; init; } = 1;

    /// <summary>1 ページあたりの件数。</summary>
    public int PageSize { get; init; } = 20;

    /// <summary>全体の件数。</summary>
    public int TotalCount { get; init; }

    /// <summary>総ページ数。</summary>
    public int TotalPages => PageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));

    /// <summary>前のページがあるか。</summary>
    public bool HasPrevious => Page > 1;

    /// <summary>次のページがあるか。</summary>
    public bool HasNext => Page < TotalPages;

    /// <summary>このページの先頭が全体の何件目か（1 始まり）。件数 0 のときは 0。</summary>
    public int FirstItemIndex => TotalCount == 0 ? 0 : ((Page - 1) * PageSize) + 1;

    /// <summary>このページの末尾が全体の何件目か。</summary>
    public int LastItemIndex => Math.Min(Page * PageSize, TotalCount);

    /// <summary>空の結果を作る。</summary>
    public static PagedResult<T> Empty(int page = 1, int pageSize = 20)
        => new() { Page = page, PageSize = pageSize };
}

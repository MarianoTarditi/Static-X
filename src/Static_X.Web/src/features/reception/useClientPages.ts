import { useEffect, useState } from 'react';

/** Rows shown per page in the reception lists (occupants, tablets and offline records). */
export const RECEPTION_LIST_PAGE_SIZE = 10;

interface PagedSource {
  hasNextPage: boolean;
  isFetchingNextPage: boolean;
  isError: boolean;
  fetchNextPage: () => Promise<unknown>;
}

/**
 * Keeps requesting the remaining server pages of a cursor-based list so its full size is known.
 * These lists are small (people inside, tablets, pending offline records), and the screen pages them locally.
 */
export function useLoadAllPages(source: PagedSource) {
  const { hasNextPage, isFetchingNextPage, isError, fetchNextPage } = source;
  useEffect(() => {
    if (hasNextPage && !isFetchingNextPage && !isError) void fetchNextPage();
  }, [hasNextPage, isFetchingNextPage, isError, fetchNextPage]);
}

/** Local pagination over an already loaded list; the page is clamped when the list shrinks. */
export function useClientPage<T>(items: T[] | undefined, pageSize = RECEPTION_LIST_PAGE_SIZE) {
  const [requested, setPage] = useState(1);
  const totalCount = items?.length ?? 0;
  const page = Math.min(requested, Math.max(1, Math.ceil(totalCount / pageSize)));
  const rows = items?.slice((page - 1) * pageSize, page * pageSize);
  return { page, setPage, rows, totalCount, pageSize };
}

import { useEffect } from 'react';

/** Sets the document title as "<page>, Static-X". */
export function usePageTitle(title: string) {
  useEffect(() => {
    document.title = title ? `${title}, Static-X` : 'Static-X';
  }, [title]);
}

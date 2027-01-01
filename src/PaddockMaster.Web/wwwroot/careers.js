// Saved careers, kept in this browser.
const open = new Promise((resolve, reject) => {
  const request = indexedDB.open('paddock-master', 1);
  request.onupgradeneeded = () => request.result.createObjectStore('files', { keyPath: 'path' });
  request.onsuccess = () => resolve(request.result);
  request.onerror = () => reject(request.error);
});

async function run(mode, action) {
  const transaction = (await open).transaction('files', mode);
  const request = action(transaction.objectStore('files'));
  return new Promise((resolve, reject) => {
    transaction.oncomplete = () => resolve(request.result);
    transaction.onerror = transaction.onabort = () => reject(transaction.error);
  });
}

export const load = () => run('readonly', files => files.getAll());
export const store = file => run('readwrite', files => files.put(file));
export const forget = path => run('readwrite', files => files.delete(path));

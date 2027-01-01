// The memory the page and the game share, in 32-bit numbers.
export const KEYS_IN = 0;    // keys the page has put in
export const KEYS_OUT = 1;   // keys the game has taken
export const DRAWN = 2;      // frames the page has drawn
export const CELLS = 3;      // times the page has resized the text
export const NEVER = 4;      // never changes; waiting on it is sleeping
export const KEYS = 8;       // the last 256 keys
export const SIZE = (KEYS + 256) * 4;
export const FRAMES_AHEAD = 4;

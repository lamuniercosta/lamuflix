import { execFileSync } from 'node:child_process';
import { copyFileSync, mkdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';

export const SEED_MOVIES = [
  {
    source: 'Big Buck Bunny (2008).mp4',
    relativePath: 'seeded/Big Buck Bunny (2008)',
    title: 'Big Buck Bunny',
    year: 2008,
    imdbId: 'tt2008001',
    genre: 'Animation, Comedy',
    runtimeMinutes: 10,
    rating: '8.0',
  },
  {
    source: 'Elephants Dream (2006).mp4',
    relativePath: 'seeded/Elephants Dream (2006)',
    title: 'Elephants Dream',
    year: 2006,
    imdbId: 'tt2006001',
    genre: 'Drama',
    runtimeMinutes: 11,
    rating: '7.6',
  },
];

// DEV-575 AC12: 30 s MKVs with Cues, 2 s keyframes and ambient same-origin playback.
// Generated into the Compose library so the seeded movies exercise real ffmpeg conversion.
export const DEV575_HLS_FIXTURES = [
  {
    title: 'DEV575 AC3 Conversion',
    year: 2008,
    imdbId: 'tt2008002',
    genre: 'Animation, Comedy',
    runtimeMinutes: 1,
    rating: '8.2',
    relativePath: 'hls/DEV575 AC3 Conversion (2008)',
    codec: 'ac3',
    subtitleText: 'DEV-575 AC3 subtitle cue.',
    audio: ['-c:a', 'ac3', '-b:a', '96k', '-ac', '2'],
  },
  {
    title: 'DEV575 DTS Conversion',
    year: 2008,
    imdbId: 'tt2008003',
    genre: 'Animation, Comedy',
    runtimeMinutes: 1,
    rating: '8.3',
    relativePath: 'hls/DEV575 DTS Conversion (2008)',
    codec: 'dts',
    audio: [
      '-strict',
      '-2',
      '-c:a',
      'dca',
      '-b:a',
      '1411k',
      '-sample_fmt',
      's32',
      '-ac',
      '2',
      '-ar',
      '48000',
    ],
  },
  {
    title: 'DEV575 AAC Direct',
    year: 2008,
    imdbId: 'tt2008004',
    genre: 'Animation, Comedy',
    runtimeMinutes: 1,
    rating: '8.4',
    relativePath: 'hls/DEV575 AAC Direct (2008)',
    codec: 'aac',
    audio: ['-c:a', 'aac', '-b:a', '96k', '-ac', '2'],
  },
];

export const ALL_SEED_MOVIES = [...SEED_MOVIES, ...DEV575_HLS_FIXTURES];

export const FOR_YOU_CATALOG_MOVIES = Array.from({ length: 26 }, (_, index) => {
  const ordinal = String(index + 1).padStart(2, '0');
  const title = `For You Catalog ${ordinal}`;
  const year = 2001 + index;

  return {
    source: 'Big Buck Bunny (2008).mp4',
    relativePath: `for-you-catalog/${title} (${year})`,
    filename: `${title} (${year}).mp4`,
    title,
    year,
    imdbId: `tt9910${String(index + 1).padStart(3, '0')}`,
    genre: 'Animation, Comedy',
    runtimeMinutes: 10,
    rating: '7.0',
    director: 'Smoke Fixture',
    plot: 'For You catalog fixture: animation comedy friends adventure.',
  };
});

export const OUTSIDE_LIBRARY_FIXTURE = {
  tmdbId: 945961,
  title: 'Outside Library Movie',
  releaseYear: 1995,
  reason: 'Recommended for Big Buck Bunny and Elephants Dream',
};

export const DEV589_SMOKE_FIXTURE = {
  marked: { tmdbId: 946002, title: 'Marked Seed', releaseYear: 2002 },
  candidate: { tmdbId: 946001, title: 'Marked Seed Target', releaseYear: 2001 },
  decoy: { tmdbId: 946000, title: 'Decoy Representative', releaseYear: 2000 },
  collectionId: 777589,
  seedTitle: 'Big Buck Bunny',
  markedSeedTitle: 'Elephants Dream',
  markedImdbId: 'tt9460020',
};

export const DEV571_OUTSIDE_LIBRARY_EVIDENCE = [
  {
    tmdbId: 945970,
    title: 'Below Floor Contender',
    releaseYear: 1996,
    imdbId: 'tt9459701',
    outcome: 'Complete',
    rating: 5.9,
    votes: 2500,
    collectionId: null,
  },
  {
    tmdbId: 945971,
    title: 'Next Eligible Survivor',
    releaseYear: 1997,
    imdbId: 'tt9459711',
    outcome: 'Complete',
    rating: 7.4,
    votes: 4200,
    collectionId: null,
  },
  {
    tmdbId: 945972,
    title: 'Collection Representative',
    releaseYear: 1998,
    imdbId: 'tt9459721',
    outcome: 'Complete',
    rating: 7.8,
    votes: 5100,
    collectionId: 777001,
  },
  {
    tmdbId: 945973,
    title: 'Collection Follow-up',
    releaseYear: 1999,
    imdbId: 'tt9459731',
    outcome: 'Complete',
    rating: 8.1,
    votes: 6200,
    collectionId: 777001,
  },
];

export const BASELINE_OUTSIDE_LIBRARY_EVIDENCE = {
  ...OUTSIDE_LIBRARY_FIXTURE,
  imdbId: null,
  outcome: 'ConfirmedAbsence',
  rating: null,
  votes: null,
  collectionId: null,
};

export const RESERVED_MOVIE = {
  source: 'Sintel (2010).mp4',
  title: 'Sintel',
  year: 2010,
  imdbId: 'tt2010001',
  genre: 'Animation',
  runtimeMinutes: 15,
  rating: '7.7',
  folders: {
    initial: 'pending/Sintel (2010)',
    retry: 'pending-retry/Sintel (2010)',
  },
};

export const MANUAL_MATCH_MOVIES = [
  {
    smokeId: 'SMOKE-001',
    source: 'Big Buck Bunny (2008).mp4',
    title: 'Memento',
    year: 2000,
    imdbId: 'tt0209144',
    rating: '8.4',
    director: 'Christopher Nolan',
    genre: 'Thriller',
    runtimeMinutes: 113,
  },
  {
    smokeId: 'SMOKE-002',
    source: 'Elephants Dream (2006).mp4',
    title: 'O Brother, Where Art Thou',
    year: 2000,
    imdbId: 'tt0190590',
    rating: '7.7',
    director: 'Joel Coen',
    genre: 'Comedy',
    runtimeMinutes: 107,
  },
].map((movie) => ({
  ...movie,
  relativePath: `manual-match/${movie.title} (${movie.year})`,
  filename: `${movie.title} (${movie.year}).mp4`,
}));

const OTHER_MOVIE = {
  source: 'Tears of Steel (2012).mp4',
  relativePath: 'available/Tears of Steel (2012)',
};

export const SUBTITLE_FIXTURES = {
  listed: {
    title: 'Big Buck Bunny',
    relativePath: 'seeded/Big Buck Bunny (2008)',
    primaryFileName: 'Big Buck Bunny (2008).mp4',
    tracks: [
      {
        fileName: 'Big Buck Bunny (2008).default.srt',
        label: 'Default',
        language: 'und',
        isDefault: true,
        cueText: 'Default subtitle cue.',
      },
      {
        fileName: 'Big Buck Bunny (2008).en.srt',
        label: 'English',
        language: 'en',
        isDefault: false,
        cueText: 'English subtitle cue.',
      },
      {
        fileName: 'Big Buck Bunny (2008).pob.srt',
        label: 'Portuguese (Brazil)',
        language: 'pt-BR',
        isDefault: false,
        cueText: 'Legenda em português: ação.',
      },
    ],
  },
  broken: {
    title: 'Elephants Dream',
    relativePath: 'seeded/Elephants Dream (2006)',
    primaryFileName: 'Elephants Dream (2006).mp4',
    tracks: [
      {
        fileName: 'Elephants Dream (2006).srt',
        label: 'Subtitles',
        language: 'und',
        isDefault: false,
        cueText: null,
      },
    ],
  },
};

const SRT_CUE_WINDOW = '00:00:00,000 --> 00:00:59,000';

export const SUBTITLE_PROVIDER_FIXTURE = {
  movieTitle: 'Big Buck Bunny',
  language: 'en',
  fileId: 910525,
  release: 'Big Buck Bunny 2008 1080p DEV525-FIXTURE',
  downloadCount: 1234,
  cueText: 'Fixture subtitle applied from the provider stub.',
  srt: `1\n${SRT_CUE_WINDOW}\nFixture subtitle applied from the provider stub.\n`,
  // DEV-552 SMOKE-001 needs two selectable candidates in one batch on one movie.
  // DEV-593 FR-019 disables the installed primary candidate in the DEV-552 stack, so the batch
  // fixture carries three Movie candidates: the primary plus two tickable additional ones.
  additionalCandidates: [
    {
      fileId: 910527,
      release: 'Big Buck Bunny 2008 720p DEV552-BATCH-SECOND',
      downloadCount: 927,
      cueText: 'Second subtitle applied from the provider stub.',
      srt: `1\n${SRT_CUE_WINDOW}\nSecond subtitle applied from the provider stub.\n`,
    },
    {
      fileId: 910529,
      release: 'Big Buck Bunny 2008 480p DEV552-BATCH-THIRD',
      downloadCount: 641,
      cueText: 'Third subtitle applied from the provider stub.',
      srt: `1\n${SRT_CUE_WINDOW}\nThird subtitle applied from the provider stub.\n`,
    },
  ],
};

function writeSidecar(directory, track) {
  const body =
    track.cueText === null
      ? 'this sidecar is not a subtitle document\n'
      : `1\n${SRT_CUE_WINDOW}\n${track.cueText}\n`;
  writeFileSync(path.join(directory, track.fileName), body, 'utf8');
}

function copyMovie({ sampleLibraryDir, libraryDir, relativePath, source, filename = source }) {
  const destination = path.join(libraryDir, relativePath);
  mkdirSync(destination, { recursive: true });
  copyFileSync(path.join(sampleLibraryDir, source), path.join(destination, filename));
}

function generateDev575Fixtures(libraryDir) {
  for (const fixture of DEV575_HLS_FIXTURES) {
    const directory = path.join(libraryDir, fixture.relativePath);
    mkdirSync(directory, { recursive: true });
    const movie = path.join(directory, `${fixture.title} (${fixture.year}).mkv`);
    execFileSync(
      'ffmpeg',
      [
        '-y',
        '-hide_banner',
        '-loglevel',
        'error',
        '-f',
        'lavfi',
        '-i',
        'testsrc2=size=320x180:rate=25:duration=30',
        '-f',
        'lavfi',
        '-i',
        'sine=frequency=440:sample_rate=48000:duration=30',
        '-map',
        '0:v:0',
        '-map',
        '1:a:0',
        '-c:v',
        'libx264',
        '-preset',
        'veryfast',
        '-pix_fmt',
        'yuv420p',
        '-b:v',
        '120k',
        '-maxrate',
        '160k',
        '-bufsize',
        '320k',
        '-g',
        '50',
        '-keyint_min',
        '50',
        '-sc_threshold',
        '0',
        ...fixture.audio,
        '-f',
        'matroska',
        movie,
      ],
      { stdio: 'pipe', windowsHide: true },
    );
    if (fixture.subtitleText) {
      writeFileSync(
        path.join(directory, `${fixture.title} (${fixture.year}).srt`),
        `1\n00:00:00,000 --> 00:00:59,000\n${fixture.subtitleText}\n`,
        'utf8',
      );
    }
  }
}

export function generateFixtures({ sampleLibraryDir, libraryDir }) {
  generateDev575Fixtures(libraryDir);
  for (const movie of [...SEED_MOVIES, ...MANUAL_MATCH_MOVIES]) {
    copyMovie({
      sampleLibraryDir,
      libraryDir,
      relativePath: movie.relativePath,
      source: movie.source,
      filename: movie.filename,
    });
  }

  for (const movie of FOR_YOU_CATALOG_MOVIES) {
    copyMovie({
      sampleLibraryDir,
      libraryDir,
      relativePath: movie.relativePath,
      source: movie.source,
      filename: movie.filename,
    });
  }

  for (const relativePath of Object.values(RESERVED_MOVIE.folders)) {
    copyMovie({ sampleLibraryDir, libraryDir, relativePath, source: RESERVED_MOVIE.source });
  }

  copyMovie({
    sampleLibraryDir,
    libraryDir,
    relativePath: OTHER_MOVIE.relativePath,
    source: OTHER_MOVIE.source,
  });

  for (const fixture of Object.values(SUBTITLE_FIXTURES)) {
    const directory = path.join(libraryDir, fixture.relativePath);
    for (const track of fixture.tracks) {
      writeSidecar(directory, track);
    }
  }

  return {
    seedFolders: SEED_MOVIES.map((movie) => movie.relativePath),
    reservedFolders: { ...RESERVED_MOVIE.folders },
    forYouCatalogFolders: FOR_YOU_CATALOG_MOVIES.map((movie) => movie.relativePath),
  };
}

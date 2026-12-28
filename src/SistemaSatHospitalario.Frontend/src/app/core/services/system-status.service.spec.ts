import { parsePullRequestFromCommit } from './system-status.service';

describe('parsePullRequestFromCommit', () => {
  it('reads a standard GitHub merge commit and its PR title', () => {
    const result = parsePullRequestFromCommit({
      sha: '1234567890abcdef',
      commit: {
        message: 'Merge pull request #166 from IngJoseBracamonte/feature/example\n\nfeat(example): add system status refresh',
        committer: { date: '2026-12-28T17:44:32Z' }
      }
    });

    expect(result).toEqual({
      number: 166,
      title: 'feat(example): add system status refresh',
      url: 'https://github.com/IngJoseBracamonte/Sistema2020Excelencia/pull/166',
      commitSha: '1234567890ab',
      commitDate: '2026-12-28T17:44:32Z'
    });
  });

  it('reads a squash-merged PR from the subject suffix', () => {
    const result = parsePullRequestFromCommit({
      sha: 'abcdef1234567890',
      commit: { message: 'fix(status): refresh deployment details (#165)' }
    });

    expect(result?.number).toBe(165);
    expect(result?.title).toBe('fix(status): refresh deployment details');
  });

  it('ignores commits that are not associated with a pull request', () => {
    const result = parsePullRequestFromCommit({
      sha: 'abcdef1234567890',
      commit: { message: 'docs: correct spelling in readme' }
    });

    expect(result).toBeNull();
  });
});

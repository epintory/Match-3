using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.SocialPlatforms.Impl;
using UnityEngine.UIElements;

public class MatchableGrid : GridSystem<Matchable>
{
    private MatchablePool pool;
    private ScoreManager score;
    private HintIndicator hint;
    private AudioMixer audioMixer;

    [SerializeField] private Vector3 offscreenOffset;

    [SerializeField]
    private List<Matchable> possibleMoves;

    // Lazy initialization - get references when needed
    private MatchablePool Pool
    {
        get
        {
            if (pool == null)
                pool = (MatchablePool)MatchablePool.Instance;
            return pool;
        }
    }

    private ScoreManager Score
    {
        get
        {
            if (score == null)
                score = ScoreManager.Instance;
            return score;
        }
    }

    private HintIndicator Hint
    {
        get
        {
            if (hint == null)
                hint = HintIndicator.Instance;
            return hint;
        }
    }

    private AudioMixer Audio
    {
        get
        {
            if (audioMixer == null)
                audioMixer = AudioMixer.Instance;
            return audioMixer;
        }
    }

    public IEnumerator Reset()
    {
        for (int y = 0; y != Dimensions.y; ++y)
            for (int x = 0; x != Dimensions.x; ++x)
                if (!IsEmpty(x, y))
                    Pool.ReturnObjectToPool(RemoveItemAt(x, y));

        yield return StartCoroutine(PopulateGrid(false, true));
        CheckPossibleMoves();
    }

    public IEnumerator PopulateGrid(bool allowMatches = false, bool initialPopulation = false)
    {
        //list of new matchables added during population
        List<Matchable> newMatchables = new List<Matchable>();

        Matchable newMatchable;
        Vector3 onscreenPosition;

        for (int y = 0; y != Dimensions.y; ++y)
            for (int x = 0; x != Dimensions.x; ++x)
                if (IsEmpty(x, y))
                {
                    //get a matchable from the pool
                    newMatchable = Pool.GetRandomMatchable();

                    //position the matchable off screen
                    newMatchable.transform.position = transform.position + new Vector3(x, y) + offscreenOffset;

                    //activate the matchable
                    newMatchable.gameObject.SetActive(true);

                    //tell this matchable where it is in the grid
                    newMatchable.position = new Vector2Int(x, y);

                    // place the matchable in the grid
                    PutItemAt(newMatchable, x, y);

                    //add the new matchable to the list
                    newMatchables.Add(newMatchable);

                    //what was the initial type of the new matchable?
                    int type = newMatchable.Type;

                    while (!allowMatches && IsPartOfAMatch(newMatchable))
                    {
                        //change the matchable's type until it's not a match anymore
                        if (Pool.NextType(newMatchable) == type)
                        {
                            Debug.LogWarning("Failed to find a matchable type that didn't match at (" + x + ", " + y + ")");
                            Debug.Break();
                            yield return null;
                            break;
                        }
                    }
                }
        //move each matchable to its on screen position, yielding until the last has finished
        for (int i = 0; i != newMatchables.Count; ++i)
        {
            //calculate  the future on screen position of the matchable
            onscreenPosition = transform.position + new Vector3(newMatchables[i].position.x, newMatchables[i].position.y);

            //play a landing sound after a delay when the matchable lands in position
            StartCoroutine(Audio.PlayDelayedSound(SoundEffects.land, 1f / newMatchables[i].Speed));

            //move the  matchable to its on screen position
            if (i == newMatchables.Count - 1)
                yield return StartCoroutine(newMatchables[i].MoveToPosition(onscreenPosition));
            else
                StartCoroutine(newMatchables[i].MoveToPosition(onscreenPosition));

            //pause for 1/10 of a second after each for a cool effect
            if (initialPopulation)
                yield return new WaitForSeconds(0.1f);
        }

    }

    //check if the matchable being populated is part of a match or not
    private bool IsPartOfAMatch(Matchable toMatch)
    {
        int horizontalMatches = 0,
            verticalMatches = 0;


        //first look to the left and right
        horizontalMatches += CountMatchesInDirection(toMatch, Vector2Int.left);
        horizontalMatches += CountMatchesInDirection(toMatch, Vector2Int.right);

        if (horizontalMatches > 1)
            return true;

        //look up and down
        verticalMatches += CountMatchesInDirection(toMatch, Vector2Int.up);
        verticalMatches += CountMatchesInDirection(toMatch, Vector2Int.down);

        if (verticalMatches > 1)
            return true;

        return false;
    }
    //count the number of matches on the grid starting from the matchable to match moving in the direction indicated
    private int CountMatchesInDirection(Matchable toMatch, Vector2Int direction)
    {
        int matches = 0;
        Vector2Int position = toMatch.position + direction;

        while (CheckBounds(position) && !IsEmpty(position) && GetItemAt(position).Type == toMatch.Type)
        {
            ++matches;
            position += direction;
        }
        return matches;
    }

    public IEnumerator TrySwap(Matchable[] toBeSwapped)
    {
        //make a local copy of what you're swapping so cursor doesnt overwrite
        Matchable[] copies = new Matchable[2];
        copies[0] = toBeSwapped[0];
        copies[1] = toBeSwapped[1];

        //hide the hint indicator
        Hint.CancelHint();

        //yield until matchables animate swapping
        yield return StartCoroutine(Swap(copies));

        //special cases for gems
        //if both are gems, then match everything on the grid
        if (copies[0].IsGem && copies[1].IsGem)
        {
            MatchEverything();
            yield break;
        }

        // if 1 is a gem, then match all matching colour of the other
        else if (copies[0].IsGem)
        {
            MatchEverythingByType(copies[0], copies[1].Type);
            yield break;

        }
        else if (copies[1].IsGem)
        {
            MatchEverythingByType(copies[1], copies[0].Type);
            yield break;

        }

        //check for a valid match
        Match[] matches = new Match[2];
        matches[0] = GetMatch(copies[0]);
        matches[1] = GetMatch(copies[1]);


        if (matches[0] != null)
        {
            //resolve match
            StartCoroutine(Score.ResolveMatch(matches[0]));
        }
        if (matches[1] != null)
        {
            //resolve match
            StartCoroutine(Score.ResolveMatch(matches[1]));
        }
        if (matches[0] == null && matches[1] == null)
        {
            yield return StartCoroutine(Swap(copies));

            if (ScanForMatches())
                StartCoroutine(FillAndScanGrid());
        }
        else
        {
            StartCoroutine(FillAndScanGrid());
        }
    }

    private IEnumerator FillAndScanGrid()
    {
        //collapse and repopulate the grid
        CollapseGrid();
        yield return StartCoroutine(PopulateGrid(true));
        //scan grid for chain reactions
        if (ScanForMatches())
            StartCoroutine(FillAndScanGrid());
        else
            CheckPossibleMoves();
        
    }

    public void CheckPossibleMoves()
    {
        if(ScanForMoves() == 0)
        {
            //no moves
            GameManager.Instance.NoMoreMoves();
        }
        else
        {
            //offer a hint
            Hint.StartAutoHint(possibleMoves[Random.Range(0, possibleMoves.Count)].transform);
        }
    }
    private IEnumerator Swap(Matchable[] toBeSwapped)
    {
        //swap them in the grid data structure
        SwapItemsAt(toBeSwapped[0].position, toBeSwapped[1].position);

        //tell the matchables ther new positions
        Vector2Int temp = toBeSwapped[0].position;
        toBeSwapped[0].position = toBeSwapped[1].position;
        toBeSwapped[1].position = temp;

        //get the world position of both
        Vector3[] worldPosition = new Vector3[2];
        worldPosition[0] = toBeSwapped[0].transform.position;
        worldPosition[1] = toBeSwapped[1].transform.position;

        //play swap sound
        Audio.PlaySound(SoundEffects.swap);

        //move them to their new positions on screen
        StartCoroutine(toBeSwapped[0].MoveToPosition(worldPosition[1]));
        yield return StartCoroutine(toBeSwapped[1].MoveToPosition(worldPosition[0]));
    }

    private Match GetMatch(Matchable toMatch)
    {
        Match match = new Match(toMatch);

        Match horizontalMatch,
                verticalMatch;

        //first get horizontal matches to the lef and right
        horizontalMatch = GetMatchesInDirection(match, toMatch, Vector2Int.left);
        horizontalMatch.Merge(GetMatchesInDirection(match, toMatch, Vector2Int.right));

        horizontalMatch.orientation = Orientation.horizontal;

        if (horizontalMatch.Count > 1)
        {
            match.Merge(horizontalMatch);
            //scan for vertical branches
            GetBranches(match, horizontalMatch, Orientation.vertical);

        }
        //then get vertical matches up and down
        verticalMatch = GetMatchesInDirection(match, toMatch, Vector2Int.up);
        verticalMatch.Merge(GetMatchesInDirection(match, toMatch, Vector2Int.down));

        verticalMatch.orientation = Orientation.vertical;

        if (verticalMatch.Count > 1)
        {
            match.Merge(verticalMatch);
            //scan for horizontal branches
            GetBranches(match, verticalMatch, Orientation.horizontal);
        }

        if (match.Count == 1)
            return null;

        return match;
    }

    //add each matcing matchable in the direction to a match and return it
    private Match GetMatchesInDirection(Match tree, Matchable toMatch, Vector2Int direction)
    {
        Match match = new Match();
        Vector2Int position = toMatch.position + direction;
        Matchable next;

        while (CheckBounds(position) && !IsEmpty(position))
        {
            next = GetItemAt(position);
            if (next.Type == toMatch.Type && next.Idle)
            {
                if (!tree.Contains(next))
                    match.AddMatchable(next);
                else
                    match.AddUnlisted();

                position += direction;
            }
            else
                break;


        }
        return match;
    }
    private void GetBranches(Match tree, Match branchToSearch, Orientation perpendicular)
    {
        Match branch;

        foreach (Matchable matchable in branchToSearch.Matchables)
        {
            branch = GetMatchesInDirection(tree, matchable, perpendicular == Orientation.horizontal ? Vector2Int.left : Vector2Int.down);
            branch.Merge(GetMatchesInDirection(tree, matchable, perpendicular == Orientation.horizontal ? Vector2Int.right : Vector2Int.up));

            branch.orientation = perpendicular;

            if (branch.Count > 1)
            {
                tree.Merge(branch);
                GetBranches(tree, branch, perpendicular == Orientation.horizontal ? Orientation.vertical : Orientation.horizontal);
            }

        }
    }
    private void CollapseGrid()
    {
        //for (int x = 0; x != Dimensions.x; ++x)
        //    for (int yEmpty = 0; yEmpty != Dimensions.y - 1; ++yEmpty)
        //        if (IsEmpty(x, yEmpty))
        //            for (int yNotEmpty = yEmpty + 1; yNotEmpty != Dimensions.y; ++yNotEmpty)
        //                if (!IsEmpty(x, yNotEmpty) && GetItemAt(x, yNotEmpty).Idle)
        //                {
        //                    MoveMatchableToPosition(GetItemAt(x, yNotEmpty), x, yEmpty);
        //                    //move tthe matchable from NotEmpty to Empty
        //                    break;
        //                }

        for (int x = 0; x != Dimensions.x; ++x)
            for (int y = 0; y != Dimensions.y; ++y)
                if (IsEmpty(x, y))
                {
                    for (int k = y + 1; k != Dimensions.y; ++k)
                        if (!IsEmpty(x, k) && GetItemAt(x, k).Idle)
                        {
                            MoveMatchableToPosition(GetItemAt(x, k), x, y);
                            break;
                        }
                }

    }

    private void MoveMatchableToPosition(Matchable toMove, int x, int y)
    {
        //move the matchable to its new position in the grid
        MoveItemTo(toMove.position, new Vector2Int(x, y));

        //update the matchable's internal grid positiion
        toMove.position = new Vector2Int(x, y);

        //start animation to move it on screen
        StartCoroutine(toMove.MoveToPosition(transform.position + new Vector3(x, y)));

        //play a landing sound after a delay when the matchable lands in position
        StartCoroutine(Audio.PlayDelayedSound(SoundEffects.land, 1f / toMove.Speed));
    }

    private bool ScanForMatches()
    {
        bool madeAMatch = false;
        Matchable toMatch;
        Match match;

        for (int y = 0; y != Dimensions.y; ++y)
            for (int x = 0; x != Dimensions.x; ++x)
                if (!IsEmpty(x, y))
                {
                    toMatch = GetItemAt(x, y);

                    if (!toMatch.Idle)
                        continue;

                    match = GetMatch(toMatch);

                    if (match != null)
                    {
                        madeAMatch = true;
                        StartCoroutine(Score.ResolveMatch(match));
                    }
                }

        return madeAMatch;
    }

    public void MatchAllAdjacent(Matchable powerup)
    {
        Match allAdjacent = new Match();

        for (int y = powerup.position.y - 1; y != powerup.position.y + 2; ++y)
            for (int x = powerup.position.x - 1; x != powerup.position.x + 2; ++x)
                if (CheckBounds(x, y) && !IsEmpty(x, y) && GetItemAt(x, y).Idle)
                    allAdjacent.AddMatchable(GetItemAt(x, y));

        StartCoroutine(Score.ResolveMatch(allAdjacent, MatchType.match4));
        Audio.PlaySound(SoundEffects.powerup);
    }

    public void MatchRowAndColumn(Matchable powerup)
    {
        Match rowAndColumn = new Match();

        for (int y = 0; y != Dimensions.y; ++y)
            if (CheckBounds(powerup.position.x, y) && !IsEmpty(powerup.position.x, y) && GetItemAt(powerup.position.x, y).Idle)
                rowAndColumn.AddMatchable(GetItemAt(powerup.position.x, y));

        for (int x = 0; x != Dimensions.x; ++x)
            if (CheckBounds(x, powerup.position.y) && !IsEmpty(x, powerup.position.y) && GetItemAt(x, powerup.position.y).Idle)
                rowAndColumn.AddMatchable(GetItemAt(x, powerup.position.y));

        StartCoroutine(Score.ResolveMatch(rowAndColumn, MatchType.cross));
        Audio.PlaySound(SoundEffects.powerup);
    }

    public void MatchEverythingByType(Matchable gem, int type)
    {
        Match everythingByType = new Match(gem);

        for (int y = 0; y != Dimensions.y; ++y)
            for (int x = 0; x != Dimensions.x; ++x)
                if (CheckBounds(x, y) && !IsEmpty(x, y) && GetItemAt(x, y).Idle && GetItemAt(x, y).Type == type)
                    everythingByType.AddMatchable(GetItemAt(x, y));

        StartCoroutine(Score.ResolveMatch(everythingByType, MatchType.match5));
        StartCoroutine(FillAndScanGrid());
        Audio.PlaySound(SoundEffects.powerup);
    }

    public void MatchEverything()
    {
        Match everything = new Match();
        for (int y = 0; y != Dimensions.y; ++y)
            for (int x = 0; x != Dimensions.x; ++x)
                if (CheckBounds(x, y) && !IsEmpty(x, y) && GetItemAt(x, y).Idle)
                    everything.AddMatchable(GetItemAt(x, y));

        StartCoroutine(Score.ResolveMatch(everything, MatchType.match5));
        StartCoroutine(FillAndScanGrid());
        Audio.PlaySound(SoundEffects.powerup);
    }

    private int ScanForMoves()
    {
        possibleMoves = new List<Matchable>();

        for (int y = 0; y != Dimensions.y; ++y)
            for (int x = 0; x != Dimensions.x; ++x)
                if (CheckBounds(x, y) && !IsEmpty(x, y) && CanMove(GetItemAt(x, y)))
                    possibleMoves.Add(GetItemAt(x, y));

        return possibleMoves.Count;
    }

    private bool CanMove(Matchable toCheck)
    {
        if (CanMove(toCheck, Vector2Int.up) || CanMove(toCheck, Vector2Int.right) || 
            CanMove(toCheck, Vector2Int.down) || CanMove(toCheck, Vector2Int.left))
            return true;

        if (toCheck.IsGem)
            return true;

        return false;
    }

    private bool CanMove(Matchable toCheck, Vector2Int direction)
    {
        Vector2Int position1 = toCheck.position + direction * 2,
                   position2 = toCheck.position + direction * 3;

        if (IsAPotentialMatch(toCheck, position1, position2))
            return true;

        Vector2Int cw = new Vector2Int(direction.y, -direction.x),
                   ccw = new Vector2Int(-direction.y, direction.x);

        position1 = toCheck.position + direction + cw;
        position2 = toCheck.position + direction * 2 + cw;

        if (IsAPotentialMatch(toCheck, position1, position2))
            return true;

        position2 = toCheck.position + direction + ccw;

        if (IsAPotentialMatch(toCheck, position1, position2))
            return true;

        position1 = toCheck.position + direction + ccw;
        position2 = toCheck.position + direction * 2 + ccw;

        if (IsAPotentialMatch(toCheck, position1, position2))
            return true;

        return false;
    }

    private bool IsAPotentialMatch(Matchable toCompare, Vector2Int position1, Vector2Int position2)
    {
        if (CheckBounds(position1) && CheckBounds(position2) &&
            !IsEmpty(position1) && !IsEmpty(position2) &&
            GetItemAt(position1).Idle && GetItemAt(position2).Idle &&
            GetItemAt(position1).Type == toCompare.Type && GetItemAt(position2).Type == toCompare.Type)
            return true;
        return false;
    }

    public void ShowHint()
    {
        Hint.IndicateHint(possibleMoves[Random.Range(0, possibleMoves.Count)].transform);
    }
}

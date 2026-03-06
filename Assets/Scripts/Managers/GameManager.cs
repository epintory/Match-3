using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
using System.Collections;
using System.Security.Principal;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class GameManager : Singleton<GameManager>
{
    private MatchablePool pool;
    private MatchableGrid grid;
    private Cursor cursor;
    private AudioMixer audioMixer;
    private ScoreManager score;

    [SerializeField]
    private Fader loadingScreen,
                    darkener;

    [SerializeField]
    private Text finalScoreText;

    [SerializeField]
    private Movable resultsPage;

    [SerializeField]
    private bool levelIsTimed;
    [SerializeField]
    private LevelTimer timer;
    [SerializeField]
    private float timeLimit;

    //the dimensions of the matchable grid, set in the inspector
    [SerializeField] private Vector2Int dimensions;

    // a UI text object for displaying the contents of the grid datas
    // for testing and debuggin purposes only
    [SerializeField] private Text gridOutput;
    [SerializeField] private bool debugMode;

    private void Start()
    {
        //get references to other important game objects
        pool = (MatchablePool) MatchablePool.Instance;
        grid = (MatchableGrid) MatchableGrid.Instance;
        cursor = Cursor.Instance;
        audioMixer = AudioMixer.Instance;
        score = ScoreManager.Instance;

        //set up the scene
        StartCoroutine(Setup());
    }

    //remember to comment this out before building
    private void Update()
    {
        if (debugMode && Input.GetButtonDown("Jump"))
            NoMoreMoves();
    }
    private IEnumerator Setup()
    {
        //disable user input
        cursor.enabled = false;

        //unhide loading screen
        loadingScreen.Hide(false);

        //if level is timed, set the timer
        if(levelIsTimed)
            timer.SetTimer(timeLimit);

        //hide the results page and darkener
        resultsPage.gameObject.SetActive(false);
        darkener.Hide(true);

        // pool the matchables
        pool.PoolObjects(dimensions.x * dimensions.y * 2);

        //create the grid
        grid.InitializeGrid(dimensions);

        //fade out loading screen
        StartCoroutine(loadingScreen.Fade(0));

        //start background music
        audioMixer.PlayMusic();

        //populate the grid
        yield return StartCoroutine(grid.PopulateGrid(false, true));

        //Check for gridlock and offer the player a hint if they need it
        grid.CheckPossibleMoves();

        //enable user input
        cursor.enabled = true;

        //if  level is timed, start the timer
        if(levelIsTimed)
            StartCoroutine(timer.Countdown());
    }
    public void NoMoreMoves()
    {
        //if the level is timed, reward the player for running out of moves
        if (levelIsTimed)
            grid.MatchEverything();
        //if the level is not timed, end the game
        else
            GameOver(); 
    }

    public void GameOver()
    {
        //get and update the final score for the result page
        finalScoreText.text = score.Score.ToString();

        //disable the cursor
        cursor.enabled = false;

        //show the results page
        resultsPage.gameObject.SetActive(true);

        //unhide the darkener and fade in
        darkener.Hide(false);
        StartCoroutine(darkener.Fade(0.75f));

        //move the results page onto the screen
        StartCoroutine(resultsPage.MoveToPosition(new Vector2(Screen.width / 2, Screen.height / 2)));
    }
    private IEnumerator Quit()
    {
        yield return StartCoroutine(loadingScreen.Fade(1));
        SceneManager.LoadScene("MainMenu");
    }

    public void QuitButtonPressed()
    {
        StartCoroutine(Quit());
    }
    private IEnumerator Retry()
    {
        //fade out the darkener
        StartCoroutine(resultsPage.MoveToPosition(new Vector2(Screen.width / 2, Screen.height / 2) + Vector2.down * 1000));
        yield return StartCoroutine(darkener.Fade(0));
        darkener.Hide(true);

        //reset the cursor, game grid, timer and score
        if(levelIsTimed)
            timer.SetTimer(timeLimit);
        cursor.Reset();
        score.Reset();
        yield return StartCoroutine(grid.Reset());

        cursor.enabled = true;
    }

    public void RetryButtonPressed()
    {
        StartCoroutine(Retry());
    }
}
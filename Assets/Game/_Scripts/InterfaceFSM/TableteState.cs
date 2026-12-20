using UnityEngine;

public class TableteState : FsmState
{
    private GameContext _context;
    private float _zoom;
    public TableteState(GameContext context, FSM fsm, string id, float zoom = 7.3f) : base(fsm, id)
    {
        _context = context;
        _zoom = zoom;
    }

    public override void Enter()
    {
        _context?.Tablete.Raise();
        _context?.ItemInteraction.SetActive(false);

        
    }

    public override void Exit()
    {
        _context?.Tablete.Lower();
    }

    public override void Update()
    {
        if(PlayerInput.isSwitchForward())
        {
            base._FSM.SetState(InterfaceStatesIds.InspectionState());
        }
    }
}
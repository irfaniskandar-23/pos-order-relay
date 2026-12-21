type AssistantWelcomeProps = {
  animateGreeting: boolean;
};

export function AssistantWelcome({ animateGreeting }: AssistantWelcomeProps) {
  return (
    <div className="pip-welcome">
      <div className="pip-hero" data-animate-greeting={animateGreeting}>
        <div className="pip-intro">
          <h2>
            <span>Hi, I’m your</span> POS Order Relay Assistant.
          </h2>
          <p>Get help with store setup, order statuses, and POS sync issues.</p>
        </div>
        <div className="pip-scene" aria-hidden="true">
          <div className="pip-orbit" />
          <span className="pip-spark one">✦</span>
          <span className="pip-spark two">✧</span>
          <img src="/pip.svg" alt="" />
        </div>
      </div>
    </div>
  );
}
